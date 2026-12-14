using System.Collections.Concurrent;
using System.Text;
using System.Threading.Channels;

namespace ZeissFileWatcher;

/// <summary>
/// Watches a folder for CALYPSO "{DMC}start.txt" / "{DMC}end.txt" files and reports each new one once.
///
/// How it works:
///  1. FileSystemWatcher reports created / changed / renamed files immediately.
///  2. A periodic rescan catches anything the watcher missed (it can drop events, e.g. on network drives).
///  3. Both only put the file path into a queue; a single worker processes the queue one file at a time.
///  4. The worker waits until the file is readable and complete (retries on locked / empty / half-written
///     files), parses it, and raises <see cref="MeasurementDetected"/>.
///
/// Duplicate protection, two levels:
///  - a file version (path + size + last write time) is processed only once (cheap check, no reading);
///  - the same content of the same file is reported only once, even if the file is "touched" again.
/// If CALYPSO rewrites the file with new content (e.g. the same DMC measured again), it is reported again.
/// The source files are only read, never modified or deleted.
/// </summary>
public sealed class MeasurementFileWatcher : IDisposable
{
    private readonly string _directory;
    private readonly TimeSpan _rescanInterval;
    private readonly TimeSpan _retryDelay;
    private readonly int _maxAttempts;
    private readonly DateTime _startedAtUtc = DateTime.UtcNow;

    private readonly Channel<string> _queue = Channel.CreateUnbounded<string>();
    private readonly ConcurrentDictionary<string, byte> _queued = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _handledVersions = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _reportedContents = new(StringComparer.OrdinalIgnoreCase);
    private FileSystemWatcher? _watcher;

    /// <summary>Raised once for every new, successfully parsed measurement file.</summary>
    public event Action<MeasurementEvent>? MeasurementDetected;

    /// <summary>Raised for problems worth showing (unreadable file, invalid content, watcher error).</summary>
    public event Action<string>? Warning;

    public MeasurementFileWatcher(string directory, TimeSpan? rescanInterval = null, TimeSpan? retryDelay = null, int maxAttempts = 20)
    {
        _directory = Path.GetFullPath(directory);
        _rescanInterval = rescanInterval ?? TimeSpan.FromSeconds(5);
        _retryDelay = retryDelay ?? TimeSpan.FromMilliseconds(500);
        _maxAttempts = maxAttempts;
    }

    public string Directory => _directory;

    /// <summary>Runs until <paramref name="ct"/> is cancelled (Ctrl+C).</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        System.IO.Directory.CreateDirectory(_directory);
        StartWatcher();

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

    // ------------------------------------------------------------------ detection

    private void StartWatcher()
    {
        _watcher?.Dispose();
        _watcher = new FileSystemWatcher(_directory, "*.txt")
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
            IncludeSubdirectories = false,
            InternalBufferSize = 64 * 1024
        };
        _watcher.Created += (_, e) => Enqueue(e.FullPath);
        _watcher.Changed += (_, e) => Enqueue(e.FullPath);
        _watcher.Renamed += (_, e) => Enqueue(e.FullPath);
        _watcher.Error += (_, e) =>
        {
            // e.g. internal buffer overflow: events may have been lost – the rescan will pick the files up.
            Warning?.Invoke($"File watcher error ({e.GetException().Message}). Restarting watcher; the periodic rescan covers missed files.");
            try { StartWatcher(); } catch (Exception ex) { Warning?.Invoke($"Watcher restart failed: {ex.Message}"); }
        };
        _watcher.EnableRaisingEvents = true;
    }

    /// <summary>Safety net: periodically queue matching files written since start-up that were not handled yet.</summary>
    private async Task RescanLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_rescanInterval);
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                foreach (var file in new DirectoryInfo(_directory).EnumerateFiles("*.txt"))
                {
                    if (file.LastWriteTimeUtc >= _startedAtUtc && !IsHandled(file))
                        Enqueue(file.FullName);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Warning?.Invoke($"Cannot list {_directory}: {ex.Message}");
            }
        }
    }

    private void Enqueue(string path)
    {
        if (!MeasurementFileParser.TryParseFileName(Path.GetFileName(path), out _, out _)) return;  // not a start/end file
        if (_queued.TryAdd(path, 0))     // one queue entry per path, however many events the watcher fires
            _queue.Writer.TryWrite(path);
    }

    // ------------------------------------------------------------------ processing

    private async Task ProcessQueueAsync(CancellationToken ct)
    {
        await foreach (var path in _queue.Reader.ReadAllAsync(ct))
        {
            _queued.TryRemove(path, out _);
            try
            {
                await ProcessFileAsync(path, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Never let one bad file stop the watcher.
                Warning?.Invoke($"Unexpected error while processing {Path.GetFileName(path)}: {ex.Message}");
            }
        }
    }

    private async Task ProcessFileAsync(string path, CancellationToken ct)
    {
        var fileName = Path.GetFileName(path);
        MeasurementFileParser.TryParseFileName(fileName, out var dmc, out var eventType);
        var lastError = string.Empty;

        for (var attempt = 1; attempt <= _maxAttempts; attempt++)
        {
            // Give the writer a moment to finish before (re)reading.
            await Task.Delay(_retryDelay, ct);

            var info = new FileInfo(path);
            if (!info.Exists) return;                   // deleted / renamed away in the meantime
            if (IsHandled(info)) return;                // this exact version was already reported

            var before = (info.Length, info.LastWriteTimeUtc);
            var content = TryRead(path, out lastError);
            info.Refresh();
            if (content is null) continue;              // locked or unavailable → retry
            if (!info.Exists || (info.Length, info.LastWriteTimeUtc) != before)
            {
                lastError = "File changed while it was being read.";
                continue;                               // still being written → retry
            }

            if (!MeasurementFileParser.TryParseContent(content, out var time, out var machine, out lastError))
                continue;                               // empty or incomplete → retry

            MarkHandled(info);
            if (MarkReported(path, content))            // false = same content already reported (file only touched)
                MeasurementDetected?.Invoke(new MeasurementEvent(dmc, eventType, time, machine, path));
            return;
        }

        // Gave up for now. Not marked as handled: if the file is rewritten later (new version), it is tried again.
        Warning?.Invoke($"Skipped {fileName} after {_maxAttempts} attempts: {lastError}");
        var final = new FileInfo(path);
        if (final.Exists) MarkHandled(final);           // do not retry this same broken version forever
    }

    /// <summary>Reads without blocking CALYPSO: other processes may still write to or delete the file.</summary>
    private static string? TryRead(string path, out string error)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            error = string.Empty;
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"File is locked or unavailable ({ex.Message}).";
            return null;
        }
    }

    // ------------------------------------------------------------------ duplicate protection

    private static string VersionKey(FileInfo file) => $"{file.FullName}|{file.Length}|{file.LastWriteTimeUtc.Ticks}";

    private bool IsHandled(FileInfo file)
    {
        lock (_handledVersions) return _handledVersions.Contains(VersionKey(file));
    }

    private void MarkHandled(FileInfo file)
    {
        lock (_handledVersions) _handledVersions.Add(VersionKey(file));
    }

    /// <returns>True if this content of this file has not been reported before.</returns>
    private bool MarkReported(string path, string content)
    {
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(content.Trim())));
        lock (_reportedContents) return _reportedContents.Add($"{path}|{hash}");
    }

    public void Dispose() => _watcher?.Dispose();
}
