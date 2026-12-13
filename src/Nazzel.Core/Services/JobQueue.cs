using System.Collections.Concurrent;
using System.Threading.Channels;
using Nazzel.Core.Models;

namespace Nazzel.Core.Services;

/// <summary>
/// The download queue: a bounded number of jobs run at once, everything else waits.
/// A failing job is recorded as failed and the queue keeps going.
/// </summary>
public sealed class JobQueue : IAsyncDisposable
{
    private const int MaxWorkers = 8;

    private readonly Channel<DownloadJob> _channel = Channel.CreateUnbounded<DownloadJob>(new UnboundedChannelOptions
    {
        SingleReader = false,
        SingleWriter = false
    });

    private readonly ConcurrentDictionary<string, DownloadJob> _jobs = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _running = new(StringComparer.Ordinal);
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

    public int ActiveCount => _jobs.Values.Count(j => j.Status == JobStatus.Running);
    public int QueuedCount => _jobs.Values.Count(j => j.Status == JobStatus.Queued);

    public void Start()
    {
        if (_started) return;
        _started = true;

        for (var i = 0; i < MaxWorkers; i++)
            _workers.Add(Task.Run(WorkerLoopAsync));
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
        if (job.Status != JobStatus.Queued) return;

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
        _running[job.Id] = cts;
        try
        {
            await _runner.RunAsync(job, cts.Token);
        }
        catch (OperationCanceledException)
        {
            job.Status = JobStatus.Canceled;
            job.Stage = "done";
            job.FinishedAt = DateTimeOffset.Now;
        }
        catch (Exception ex)
        {
            // Belt and braces: the runner already handles its own errors, but a job must
            // never take the queue down with it.
            job.Status = JobStatus.Error;
            job.ErrorCode = "download_failed";
            job.Error = ex.Message;
            job.Stage = "done";
            job.FinishedAt = DateTimeOffset.Now;
        }
        finally
        {
            _running.TryRemove(job.Id, out _);
            Save(force: true);
        }
    }

    public void Enqueue(DownloadJob job)
    {
        job.Status = JobStatus.Queued;
        job.Stage = "queued";
        _jobs[job.Id] = job;
        _channel.Writer.TryWrite(job);
        Save(force: true);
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

        if (job.Status == JobStatus.Queued)
        {
            job.Status = JobStatus.Canceled;
            job.Stage = "done";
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

    public DownloadJob? Retry(string id)
    {
        if (!_jobs.TryGetValue(id, out var job)) return null;
        if (job.Status is JobStatus.Queued or JobStatus.Running) return job;

        job.Status = JobStatus.Queued;
        job.Stage = "queued";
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
        foreach (var job in _jobs.Values.Where(j => j.Status is JobStatus.Done or JobStatus.Error or JobStatus.Canceled).ToList())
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
