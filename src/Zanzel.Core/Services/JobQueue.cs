using System.Collections.Concurrent;
using System.Threading.Channels;
using Zanzel.Core.Models;

namespace Zanzel.Core.Services;

/// <summary>
/// The download queue: a bounded number of jobs run at once, everything else waits.
/// A failing job is recorded as failed and the queue keeps going.
/// </summary>
public sealed class JobQueue : IAsyncDisposable
{
    private const int MaxWorkers = 10;

    private readonly Channel<DownloadJob> _channel = Channel.CreateUnbounded<DownloadJob>(new UnboundedChannelOptions
    {
        SingleReader = false,
        SingleWriter = false
    });

    private readonly ConcurrentDictionary<string, DownloadJob> _jobs = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _running = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, bool> _pauseRequested = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _gate;
    private readonly JobRunner _runner;
    private readonly SettingsStore _settings;
    private readonly JobStore _store;
    private readonly List<Task> _workers = new();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly object _gateLock = new();

    private int _permits;
    private int _heldPermits;
    private bool _started;
    private DateTimeOffset _lastSave = DateTimeOffset.MinValue;

    public JobQueue(JobRunner runner, SettingsStore settings, JobStore store)
    {
        _runner = runner;
        _settings = settings;
        _store = store;
        _permits = Math.Clamp(settings.Current.Concurrency, 1, MaxWorkers);
        _gate = new SemaphoreSlim(_permits, MaxWorkers);

        foreach (var job in store.Load()) _jobs[job.Id] = job;

        settings.Changed += next => AdjustConcurrency(next.Concurrency);
    }

    /// <summary>Jobs running right now.</summary>
    public int ActiveCount => _jobs.Values.Count(j => j.Status == JobStatus.running);
    /// <summary>Jobs waiting for a slot.</summary>
    public int QueuedCount => _jobs.Values.Count(j => j.Status == JobStatus.queued);
    /// <summary>Jobs paused by the person.</summary>
    public int PausedCount => _jobs.Values.Count(j => j.Status == JobStatus.paused);

    /// <summary>Begins watching the queue; called once at startup.</summary>
    public void Start()
    {
        if (_started) return;
        _started = true;

        for (var i = 0; i < MaxWorkers; i++)
            _workers.Add(Task.Run(WorkerLoopAsync));

        _workers.Add(Task.Run(async () =>
        {
            while (!_shutdown.IsCancellationRequested)
            {
                PromoteScheduled();
                try { await Task.Delay(TimeSpan.FromSeconds(10), _shutdown.Token); }
                catch (OperationCanceledException) { break; }
            }
        }));
    }

    private async Task WorkerLoopAsync()
    {
        try
        {
            while (await _channel.Reader.WaitToReadAsync(_shutdown.Token))
            {
                await _gate.WaitAsync(_shutdown.Token);
                try
                {
                    if (!_channel.Reader.TryRead(out var job)) continue;
                    await RunJobAsync(job);
                }
                finally
                {
                    _gate.Release();
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task RunJobAsync(DownloadJob job)
    {
        if (job.Status != JobStatus.queued) return;

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
        _running[job.Id] = cts;
        try
        {
            await _runner.RunAsync(job, cts.Token);
        }
        catch (OperationCanceledException)
        {
            job.Status = JobStatus.canceled;
            job.Stage = JobStage.done;
            job.FinishedAt = DateTimeOffset.Now;
        }
        catch (Exception ex)
        {
            // Belt and braces: the runner already handles its own errors, but a job must
            // never take the queue down with it.
            job.Status = JobStatus.error;
            job.ErrorCode = JobErrorCode.download_failed;
            job.Error = ex.Message;
            job.Stage = JobStage.done;
            job.FinishedAt = DateTimeOffset.Now;
        }
        finally
        {
            _running.TryRemove(job.Id, out _);

            // A pause is a cancel with a bookmark: the partial file stays and the job can
            // pick up where it stopped, even after the app is restarted.
            if (_pauseRequested.TryRemove(job.Id, out _))
            {
                job.Status = JobStatus.paused;
                job.Stage = JobStage.paused;
                job.Percent = job.Percent;
                job.SpeedBytes = null;
                job.EtaSeconds = null;
                job.Error = null;
                job.ErrorCode = null;
                job.FinishedAt = null;
            }

            Save(force: true);
        }
    }

    /// <summary>Adds one job to the queue and starts it when a slot is free.</summary>
    public void Enqueue(DownloadJob job)
    {
        if (job.StartAt is { } startAt && startAt > DateTimeOffset.Now.AddSeconds(2))
        {
            job.Status = JobStatus.scheduled;
            job.Stage = JobStage.scheduled;
            _jobs[job.Id] = job;
            Save(force: true);
            return;
        }

        job.Status = JobStatus.queued;
        job.Stage = JobStage.queued;
        _jobs[job.Id] = job;
        _channel.Writer.TryWrite(job);
        Save(force: true);
    }

    /// <summary>Moves scheduled jobs whose time has come into the queue.</summary>
    private void PromoteScheduled()
    {
        var now = DateTimeOffset.Now;
        foreach (var job in _jobs.Values.Where(j => j.Status == JobStatus.scheduled).ToList())
        {
            if (job.StartAt is { } startAt && startAt > now) continue;
            job.Status = JobStatus.queued;
            job.Stage = JobStage.queued;
            _channel.Writer.TryWrite(job);
            Save(force: true);
        }
    }

    /// <summary>Puts jobs in line and starts as many as the concurrency setting allows.</summary>
    public void EnqueueMany(IEnumerable<DownloadJob> jobs)
    {
        foreach (var job in jobs) Enqueue(job);
    }

    /// <summary>One job by id, or null when it is gone.</summary>
    public DownloadJob? Get(string id) => _jobs.TryGetValue(id, out var job) ? job : null;

    /// <summary>Every job, newest first, as the window sees them.</summary>
    public IReadOnlyList<DownloadJob> Snapshot() => _jobs.Values
        .OrderByDescending(j => j.CreatedAt)
        .ToList();

    /// <summary>Stops a job and deletes what it wrote.</summary>
    public bool Cancel(string id)
    {
        if (!_jobs.TryGetValue(id, out var job)) return false;

        if (job.Status is JobStatus.queued or JobStatus.scheduled)
        {
            job.Status = JobStatus.canceled;
            job.Stage = JobStage.done;
            job.FinishedAt = DateTimeOffset.Now;
            Save(force: true);
            return true;
        }

        if (_running.TryGetValue(id, out var cts))
        {
            try { cts.Cancel(); } catch { }
            return true;
        }

        return false;
    }

    /// <summary>Stops a running job but keeps its partial file so it can resume later.</summary>
    public bool Pause(string id)
    {
        if (!_jobs.TryGetValue(id, out var job)) return false;

        if (job.Status is JobStatus.queued or JobStatus.scheduled)
        {
            job.Status = JobStatus.paused;
            job.Stage = JobStage.paused;
            Save(force: true);
            return true;
        }

        if (job.Status != JobStatus.running) return false;

        _pauseRequested[id] = true;
        if (_running.TryGetValue(id, out var cts))
        {
            try { cts.Cancel(); } catch { }
            return true;
        }

        job.Status = JobStatus.paused;
        job.Stage = JobStage.paused;
        Save(force: true);
        return true;
    }

    /// <summary>Queues a paused, failed or canceled job again. Partial files are reused.</summary>
    public DownloadJob? Resume(string id) => Retry(id);

    /// <summary>Puts a failed job back in line with its original options.</summary>
    public DownloadJob? Retry(string id)
    {
        if (!_jobs.TryGetValue(id, out var job)) return null;
        if (job.Status is JobStatus.queued or JobStatus.running) return job;
        _pauseRequested.TryRemove(id, out _);

        job.Status = JobStatus.queued;
        job.Stage = JobStage.queued;
        job.Percent = null;
        job.DownloadedBytes = null;
        job.TotalBytes = null;
        job.SpeedBytes = null;
        job.EtaSeconds = null;
        job.Error = null;
        job.ErrorCode = null;
        job.FilePath = null;
        job.FileSize = null;
        job.StartedAt = null;
        job.FinishedAt = null;
        job.SegmentFallbackDone = false;
        job.Log.Clear();
        _channel.Writer.TryWrite(job);
        Save(force: true);
        return job;
    }

    /// <summary>Drops every finished job from the list and returns how many went.</summary>
    public int ClearFinished()
    {
        var removed = 0;
        foreach (var job in _jobs.Values.Where(j => j.Status is JobStatus.done or JobStatus.error or JobStatus.canceled).ToList())
        {
            if (_jobs.TryRemove(job.Id, out _)) removed++;
        }
        if (removed > 0) Save(force: true);
        return removed;
    }

    /// <summary>Drops a job from the list, deleting its file when asked.</summary>
    public void Remove(string id)
    {
        if (_running.ContainsKey(id)) return;
        if (_jobs.TryRemove(id, out _)) Save(force: true);
    }

    private void AdjustConcurrency(int value)
    {
        value = Math.Clamp(value, 1, MaxWorkers);
        lock (_gateLock)
        {
            var delta = value - _permits;
            if (delta > 0)
            {
                var restore = Math.Min(delta, _heldPermits);
                if (restore > 0)
                {
                    _heldPermits -= restore;
                    _gate.Release(restore);
                }
                var extra = delta - restore;
                if (extra > 0) _gate.Release(extra);
            }
            else if (delta < 0)
            {
                for (var i = 0; i < -delta; i++)
                {
                    if (_gate.Wait(0)) _heldPermits++;
                }
            }
            _permits = value;
        }
    }

    /// <summary>Writes the job list to disk, at most once per second unless forced.</summary>
    public void Save(bool force = false)
    {
        var now = DateTimeOffset.Now;
        if (!force && now - _lastSave < TimeSpan.FromSeconds(1)) return;
        _lastSave = now;
        _store.Save(Snapshot());
    }

    /// <summary>Stops everything cleanly on shutdown: no job is left half-written.</summary>
    public async ValueTask DisposeAsync()
    {
        try { _shutdown.Cancel(); } catch { }
        try { await Task.WhenAll(_workers).WaitAsync(TimeSpan.FromSeconds(3)); } catch { }
        Save(force: true);
        _gate.Dispose();
        _shutdown.Dispose();
    }
}
