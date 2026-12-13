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

    public int ActiveCount => _jobs.Values.Count(j => j.Status == JobStatus.running);
    public int QueuedCount => _jobs.Values.Count(j => j.Status == JobStatus.queued);
    public int PausedCount => _jobs.Values.Count(j => j.Status == JobStatus.paused);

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

    public void EnqueueMany(IEnumerable<DownloadJob> jobs)
    {
        foreach (var job in jobs) Enqueue(job);
    }

    public DownloadJob? Get(string id) => _jobs.TryGetValue(id, out var job) ? job : null;

    public IReadOnlyList<DownloadJob> Snapshot() => _jobs.Values
        .OrderByDescending(j => j.CreatedAt)
        .ToList();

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

    public async ValueTask DisposeAsync()
    {
        try { _shutdown.Cancel(); } catch { }
        try { await Task.WhenAll(_workers).WaitAsync(TimeSpan.FromSeconds(3)); } catch { }
        Save(force: true);
        _gate.Dispose();
        _shutdown.Dispose();
    }
}
