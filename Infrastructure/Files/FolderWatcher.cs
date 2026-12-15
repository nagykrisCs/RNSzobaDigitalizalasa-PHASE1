using System.Collections.Concurrent;
using System.Text;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ZeissFileWatcher.Application;
using ZeissFileWatcher.Infrastructure.Configuration;

namespace ZeissFileWatcher.Infrastructure.Files;

public enum SinkResult
{
    /// <summary>Stored durably (or already stored) – the file is finished.</summary>
    Done,

    /// <summary>Could not be stored now (e.g. database unavailable) – keep the file and try again later.</summary>
    RetryLater
}

/// <summary>Receives the files read by <see cref="FolderWatcher"/> (implemented by the worker → processing use case).</summary>
public interface IMeasurementFileSink
{
    Task<SinkResult> HandleAsync(MeasurementFile file, CancellationToken ct);
    Task<SinkResult> HandleInvalidAsync(string fileName, string filePath, string fingerprint, DateTime detectedAt, string error, CancellationToken ct);
}

/// <summary>
/// Watches the configured CALYPSO folders for {DMC}start.txt / {DMC}end.txt.
///
///  • Detection: FileSystemWatcher per folder (immediate) + a full rescan every RescanInterval, which also
///    covers missed notifications, files that were already there at start-up (restart recovery) and folders
///    that come back after a network outage. Never relies on the FileSystemWatcher alone.
///  • One queue, one worker: files are processed one at a time, in order of their last-write time.
///  • Reading never locks the file (CALYPSO is never blocked); locked / empty / half-written files are retried.
///  • A file is finished only when the sink reports Done (= stored in the database). Duplicate notifications
///    and restarts are harmless: the sink recognises an already stored file version by its fingerprint.
///  • If the sink reports RetryLater (database down), processing pauses and the file is picked up again.
/// </summary>
public sealed class FolderWatcher : IDisposable
{
    private readonly MonitoringOptions _options;
    private readonly IMeasurementFileSink _sink;
    private readonly FileArchiver _archiver;
    private readonly ILogger<FolderWatcher> _logger;
    private readonly TimeProvider _time;

    private readonly Channel<(string Path, WatchFolder Folder)> _queue = Channel.CreateUnbounded<(string, WatchFolder)>();
    private readonly ConcurrentDictionary<string, byte> _queued = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTime> _firstSeen = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, FileSystemWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, bool> _folderAvailable = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte> _finishedVersions = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _pausedUntilUtc = DateTime.MinValue;

    public FolderWatcher(IOptions<MonitoringOptions> options, IMeasurementFileSink sink, FileArchiver archiver,
        ILogger<FolderWatcher> logger, TimeProvider? time = null)
    {
        _options = options.Value;
        _sink = sink;
        _archiver = archiver;
        _logger = logger;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>Runs until cancelled.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        if (_options.Folders.Count == 0)
            throw new InvalidOperationException("No folders configured (Monitoring:Folders in appsettings.json).");

        ScanAllFolders();   // start-up: files already waiting (restart recovery) + start the watchers
        var worker = ProcessQueueAsync(ct);
        var rescan = RescanLoopAsync(ct);
        try
        {
            await Task.WhenAll(worker, rescan);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // normal shutdown
        }
    }

    /// <summary>
    /// One full pass: scan every folder and process everything found (the "--once" command and tests).
    /// The queue stays open, so the same instance can run further passes.
    /// </summary>
    public async Task RunOnceAsync(CancellationToken ct)
    {
        ScanAllFolders();
        while (_queue.Reader.TryRead(out var item))
            await ProcessItemAsync(item.Path, item.Folder, ct);
    }

    // ------------------------------------------------------------------ detection

    private async Task RescanLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_options.RescanInterval);
        while (await timer.WaitForNextTickAsync(ct))
            ScanAllFolders();
    }

    private void ScanAllFolders()
    {
        foreach (var folder in _options.Folders)
        {
            var available = Directory.Exists(folder.Path);
            var previous = _folderAvailable.TryGetValue(folder.Path, out var was) ? was : (bool?)null;
            _folderAvailable[folder.Path] = available;

            if (!available)
            {
                if (previous != false)
                    _logger.LogWarning("Folder not reachable: {Folder} – checking again every {Seconds} s.", folder.Path, _options.RescanInterval.TotalSeconds);
                StopWatcher(folder.Path);
                continue;
            }
            if (previous == false) _logger.LogInformation("Folder reachable again: {Folder}", folder.Path);

            EnsureWatcher(folder);
            try
            {
                foreach (var file in new DirectoryInfo(folder.Path).EnumerateFiles("*.txt").OrderBy(f => f.LastWriteTimeUtc))
                    if (!_finishedVersions.ContainsKey(VersionKey(file))) Enqueue(file.FullName, folder);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning("Cannot list {Folder}: {Message}", folder.Path, ex.Message);
            }
        }
    }

    private void EnsureWatcher(WatchFolder folder)
    {
        if (_watchers.ContainsKey(folder.Path)) return;
        try
        {
            var watcher = new FileSystemWatcher(folder.Path, "*.txt")
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                InternalBufferSize = 64 * 1024
            };
            watcher.Created += (_, e) => Enqueue(e.FullPath, folder);
            watcher.Changed += (_, e) => Enqueue(e.FullPath, folder);
            watcher.Renamed += (_, e) => Enqueue(e.FullPath, folder);
            watcher.Error += (_, e) =>
            {
                _logger.LogWarning("File watcher error on {Folder}: {Message} – the rescan catches up.", folder.Path, e.GetException().Message);
                StopWatcher(folder.Path);
            };
            watcher.EnableRaisingEvents = true;
            _watchers[folder.Path] = watcher;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            _logger.LogWarning("File watcher could not start on {Folder} ({Message}); the rescan still covers it.", folder.Path, ex.Message);
        }
    }

    private void StopWatcher(string path)
    {
        if (_watchers.TryRemove(path, out var watcher)) watcher.Dispose();
    }

    private void Enqueue(string path, WatchFolder folder)
    {
        if (!CalypsoFileParser.TryParseFileName(Path.GetFileName(path), out _, out _)) return;   // not a start/end file
        _firstSeen.TryAdd(path, Now());
        if (_queued.TryAdd(path, 0))
            _queue.Writer.TryWrite((path, folder));
    }

    // ------------------------------------------------------------------ processing

    private async Task ProcessQueueAsync(CancellationToken ct)
    {
        await foreach (var (path, folder) in _queue.Reader.ReadAllAsync(ct))
            await ProcessItemAsync(path, folder, ct);
    }

    private async Task ProcessItemAsync(string path, WatchFolder folder, CancellationToken ct)
    {
        var pause = _pausedUntilUtc - _time.GetUtcNow().UtcDateTime;
        if (pause > TimeSpan.Zero) await Task.Delay(pause, ct);

        _queued.TryRemove(path, out _);
        try
        {
            await ProcessFileAsync(path, folder, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error with {File}; it will be retried on the next rescan.", Path.GetFileName(path));
        }
    }

    private async Task ProcessFileAsync(string path, WatchFolder folder, CancellationToken ct)
    {
        var fileName = Path.GetFileName(path);
        CalypsoFileParser.TryParseFileName(fileName, out var dmc, out var type);
        var detectedAt = _firstSeen.TryGetValue(path, out var seen) ? seen : Now();
        var lastError = string.Empty;
        string? fingerprint = null;

        for (var attempt = 1; attempt <= _options.MaxReadAttempts; attempt++)
        {
            await Task.Delay(_options.RetryDelay, ct);   // give CALYPSO time to finish writing

            var info = new FileInfo(path);
            if (!info.Exists) return;                                   // removed or renamed in the meantime
            if (_finishedVersions.ContainsKey(VersionKey(info))) return;

            var before = (info.Length, info.LastWriteTimeUtc);
            var bytes = TryRead(path, out lastError);
            info.Refresh();
            if (bytes is null) continue;                                // locked → retry
            if (!info.Exists || (info.Length, info.LastWriteTimeUtc) != before) { lastError = "File changed while being read."; continue; }

            fingerprint = CalypsoFileParser.Fingerprint(fileName, bytes);
            var content = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true).ReadToEnd();
            if (!CalypsoFileParser.TryParseContent(content, folder.MachineNumber, out var parsed, out lastError))
                continue;                                               // empty / half-written → retry

            if (folder.MachineNumber is not null && parsed!.MachineNumber != folder.MachineNumber)
                _logger.LogWarning("{File}: machine {FileMachine} in the file, folder configured for {FolderMachine}. Using the file's value.",
                    fileName, parsed.MachineNumber, folder.MachineNumber);

            var file = new MeasurementFile(dmc, type, parsed!.RawTime, parsed.ExplicitDateTime, parsed.MachineNumber, fileName, path,
                fingerprint, ToLocal(info.LastWriteTime), ToLocal(info.CreationTime), detectedAt);

            if (await _sink.HandleAsync(file, ct) == SinkResult.RetryLater) { PauseAfterError(); return; }

            Finish(info);
            if (_archiver.AfterSuccess(path, parsed.MachineNumber, parsed.ExplicitDateTime ?? info.LastWriteTime) is { } action)
                _logger.LogInformation("{File} {Action}", fileName, action);
            return;
        }

        // Still unreadable or invalid after all attempts.
        var final = new FileInfo(path);
        if (!final.Exists) return;
        if (fingerprint is null)
        {
            _logger.LogWarning("{File} could not be read after {Attempts} attempts ({Error}); retrying on the next rescan.", fileName, _options.MaxReadAttempts, lastError);
            return;
        }

        _logger.LogWarning("{File} is invalid: {Error}", fileName, lastError);
        if (await _sink.HandleInvalidAsync(fileName, path, fingerprint, detectedAt, lastError, ct) == SinkResult.RetryLater) { PauseAfterError(); return; }
        Finish(final);
        _archiver.AfterInvalid(path, lastError);
    }

    private void PauseAfterError() =>
        _pausedUntilUtc = _time.GetUtcNow().UtcDateTime + _options.PauseAfterStorageError;

    private void Finish(FileInfo info)
    {
        _finishedVersions.TryAdd(VersionKey(info), 0);
        _firstSeen.TryRemove(info.FullName, out _);
    }

    private static byte[]? TryRead(string path, out string error)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            error = string.Empty;
            return buffer.ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"File is locked or unavailable ({ex.Message}).";
            return null;
        }
    }

    /// <summary>Cheap in-memory key so finished files are not re-read on every rescan (the database is the durable record).</summary>
    private static string VersionKey(FileInfo f) => $"{f.FullName}|{f.Length}|{f.LastWriteTimeUtc.Ticks}";

    private DateTime Now() => DateTime.SpecifyKind(_time.GetLocalNow().DateTime, DateTimeKind.Unspecified);

    private static DateTime ToLocal(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Unspecified);

    public void Dispose()
    {
        foreach (var w in _watchers.Values) w.Dispose();
    }
}
