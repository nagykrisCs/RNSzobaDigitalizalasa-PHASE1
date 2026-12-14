using System.Collections.Concurrent;
using System.Text;
using System.Threading.Channels;
using ZeissFileWatcher.Domain;
using ZeissFileWatcher.Infrastructure.Configuration;

namespace ZeissFileWatcher.Infrastructure.Files;

/// <summary>
/// Watches every configured machine folder for {DMC}start.txt / {DMC}end.txt files.
///
///  1. Detection: a FileSystemWatcher per folder (immediate) + a rescan of all folders every few seconds
///     (catches what the watcher missed – it can drop events, especially on network drives).
///     Files already in a folder at start-up are processed too: in Archive mode, a file still in the folder
///     means it has not been processed yet.
///  2. All detected paths go into ONE queue, processed one at a time (no parallel writes to the store).
///  3. Each file is read without locking it (CALYPSO is never blocked) and retried while it is locked,
///     empty or half-written. A file that stays invalid is moved to the error folder.
///  4. The parsed event goes to the handler (which saves it). ONLY if the handler succeeds is the file
///     archived. If saving fails, the file stays and is tried again on the next rescan.
///
/// A folder that is missing (e.g. network share not reachable) is reported and checked again on every rescan.
/// </summary>
public sealed class FolderWatcher : IDisposable
{
    private readonly AppSettings _settings;
    private readonly FileArchiver _archiver;
    private readonly Func<MeasurementFileEvent, bool> _handler;

    private readonly Channel<(string Path, WatchFolder Folder)> _queue = Channel.CreateUnbounded<(string, WatchFolder)>();
    private readonly ConcurrentDictionary<string, byte> _queued = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, FileSystemWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, bool> _folderAvailable = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _handledVersions = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="handler">Saves the event; returns false if saving failed (the file is then kept and retried).</param>
    public FolderWatcher(AppSettings settings, FileArchiver archiver, Func<MeasurementFileEvent, bool> handler)
    {
        _settings = settings;
        _archiver = archiver;
        _handler = handler;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        ScanAllFolders();   // start-up: files already waiting + start the watchers
        var worker = ProcessQueueAsync(ct);
        var rescan = RescanLoopAsync(ct);
        try
        {
            await Task.WhenAll(worker, rescan);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // normal shutdown (Ctrl+C)
        }
    }

    // ------------------------------------------------------------------ detection

    private async Task RescanLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_settings.RescanInterval);
        while (await timer.WaitForNextTickAsync(ct))
            ScanAllFolders();
    }

    private void ScanAllFolders()
    {
        foreach (var folder in _settings.Folders)
        {
            var available = Directory.Exists(folder.Path);
            var wasAvailable = _folderAvailable.TryGetValue(folder.Path, out var previous) ? previous : (bool?)null;
            _folderAvailable[folder.Path] = available;

            if (!available)
            {
                if (wasAvailable != false)
                    Log.Warn($"Folder not reachable: {folder.Path} – checking again every {_settings.RescanInterval.TotalSeconds:0} s.");
                StopWatcher(folder.Path);
                continue;
            }
            if (wasAvailable == false)
                Log.Info($"Folder reachable again: {folder.Path}");

            EnsureWatcher(folder);
            try
            {
                foreach (var file in new DirectoryInfo(folder.Path).EnumerateFiles("*.txt"))
                    if (!IsHandled(file)) Enqueue(file.FullName, folder);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warn($"Cannot list {folder.Path}: {ex.Message}");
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
                // e.g. buffer overflow or the network share dropped: restart on the next rescan, which also catches up.
                Log.Warn($"File watcher error on {folder.Path}: {e.GetException().Message}");
                StopWatcher(folder.Path);
            };
            watcher.EnableRaisingEvents = true;
            _watchers[folder.Path] = watcher;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            Log.Warn($"File watcher could not start on {folder.Path} ({ex.Message}); the rescan still covers it.");
        }
    }

    private void StopWatcher(string path)
    {
        if (_watchers.TryRemove(path, out var watcher)) watcher.Dispose();
    }

    private void Enqueue(string path, WatchFolder folder)
    {
        if (!CalypsoFileParser.TryParseFileName(Path.GetFileName(path), out _, out _)) return;   // not a start/end file
        if (_queued.TryAdd(path, 0))
            _queue.Writer.TryWrite((path, folder));
    }

    // ------------------------------------------------------------------ processing

    private async Task ProcessQueueAsync(CancellationToken ct)
    {
        await foreach (var (path, folder) in _queue.Reader.ReadAllAsync(ct))
        {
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
                Log.Error($"Unexpected error with {Path.GetFileName(path)}: {ex.Message}");   // one bad file never stops the app
            }
        }
    }

    private async Task ProcessFileAsync(string path, WatchFolder folder, CancellationToken ct)
    {
        var fileName = Path.GetFileName(path);
        var lastError = string.Empty;

        for (var attempt = 1; attempt <= _settings.MaxReadAttempts; attempt++)
        {
            await Task.Delay(_settings.RetryDelay, ct);   // give CALYPSO time to finish writing

            var info = new FileInfo(path);
            if (!info.Exists || IsHandled(info)) return;

            var before = (info.Length, info.LastWriteTimeUtc);
            var content = TryRead(path, out lastError);
            info.Refresh();
            if (content is null) continue;                                                   // locked → retry
            if (!info.Exists || (info.Length, info.LastWriteTimeUtc) != before) { lastError = "File changed while being read."; continue; }

            if (!CalypsoFileParser.TryParse(fileName, content, info.LastWriteTime, folder.MachineNumber, out var e, out lastError))
                continue;                                                                    // empty / half-written → retry

            if (e!.MachineNumber != folder.MachineNumber && folder.MachineNumber is not null)
                Log.Warn($"{fileName}: machine {e.MachineNumber} in the file, but the folder is configured for {folder.MachineNumber}. Using the file's value.");

            if (!_handler(e))
                return;     // not saved → keep the file, the next rescan retries it

            MarkHandled(info);
            var where = _archiver.AfterSuccess(path, e.MachineNumber, e.Timestamp);
            if (where is not null) Log.Block($"         file {where}");
            return;
        }

        Log.Warn($"{fileName} is invalid after {_settings.MaxReadAttempts} attempts: {lastError}");
        var final = new FileInfo(path);
        if (final.Exists) MarkHandled(final);
        _archiver.AfterFailure(path, lastError);
    }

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

    // ------------------------------------------------------------------ "already done" (this run only; the store detects duplicates across restarts)

    private static string Key(FileInfo f) => $"{f.FullName}|{f.Length}|{f.LastWriteTimeUtc.Ticks}";

    private bool IsHandled(FileInfo f) { lock (_handledVersions) return _handledVersions.Contains(Key(f)); }

    private void MarkHandled(FileInfo f) { lock (_handledVersions) _handledVersions.Add(Key(f)); }

    public void Dispose()
    {
        foreach (var w in _watchers.Values) w.Dispose();
    }
}
