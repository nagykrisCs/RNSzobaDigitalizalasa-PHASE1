using ZeissFileWatcher.Application;
using ZeissFileWatcher.Domain;
using ZeissFileWatcher.Infrastructure;
using ZeissFileWatcher.Infrastructure.Configuration;
using ZeissFileWatcher.Infrastructure.Files;
using ZeissFileWatcher.Infrastructure.Persistence;

// =============================================================================================
// ZEISS CALYPSO measurement collector – phase 1 prototype
//
// Watches one folder per machine for {DMC}start.txt / {DMC}end.txt, pairs them into measurements
// (T3 start, T4 end), saves them, then archives the TXT files.
//
//   dotnet run                          watch (Ctrl+C to stop)
//   dotnet run -- --list                show the stored measurements
//   dotnet run -- --create-test-files   write a sample start + end file into the first folder
// Settings: appsettings.json
// =============================================================================================

var settingsPath = File.Exists("appsettings.json") ? "appsettings.json" : Path.Combine(AppContext.BaseDirectory, "appsettings.json");
AppSettings settings;
try
{
    settings = AppSettings.Load(settingsPath);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Cannot read {settingsPath}: {ex.Message}");
    return 1;
}

Log.Configure(settings.LogFolder);
var repository = new JsonMeasurementRepository(settings.DataFile);

if (args.Contains("--list"))
{
    PrintTable(repository.GetAll());
    return 0;
}

if (args.Contains("--create-test-files"))
{
    CreateTestFiles(settings.Folders[0]);
    return 0;
}

var recorder = new MeasurementRecorder(repository, settings.MaxMeasurementDuration);

// Saves one event and prints what happened. Returns false if saving failed → the file is kept and retried.
bool Handle(MeasurementFileEvent e)
{
    try
    {
        var result = recorder.Record(e);
        var m = result.Measurement;
        var when = $"{e.Timestamp:yyyy-MM-dd HH:mm:ss}{(e.DateWasInferred ? " (date from file time)" : "")}";
        var outcome = result.Outcome switch
        {
            RecordOutcome.Started => $"measurement #{m.Id} started",
            RecordOutcome.Completed => $"measurement #{m.Id} completed, duration {m.Duration:hh\\:mm\\:ss}",
            RecordOutcome.CompletedLateStart => $"start added to measurement #{m.Id} (end came first), duration {m.Duration:hh\\:mm\\:ss}",
            RecordOutcome.EndWithoutStart => $"no matching start → measurement #{m.Id} saved as EndWithoutStart",
            _ => $"already stored (measurement #{m.Id}) – skipped"
        };

        Log.Block($"[{e.MachineNumber}] {e.Kind.ToString().ToUpperInvariant(),-5} DMC {e.DmcCode}  {when}\n         → {outcome}");
        if (result.Replaced is { } old)
            Log.Warn($"Measurement #{old.Id} (same DMC, same machine) never got an end file → marked StartWithoutEnd.");
        return true;
    }
    catch (Exception ex)
    {
        Log.Error($"Could not save {e.FileName}: {ex.Message.TrimEnd('.')}. The file stays and will be retried.");
        return false;
    }
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

var version = typeof(MeasurementRecorder).Assembly.GetName().Version?.ToString(3) ?? "dev";
Log.Info($"ZEISS file watcher {version} | settings: {Path.GetFullPath(settingsPath)}");
Log.Info($"Watching {settings.Folders.Count} folder(s): {string.Join(", ", settings.Folders.Select(f => f.Path))}");
Log.Info($"After saving: {settings.AfterProcessing}{(settings.AfterProcessing == AfterProcessingAction.Archive ? $" → {settings.ArchiveFolder}" : "")} | data: {repository.FilePath} | Ctrl+C to stop");

using var watcher = new FolderWatcher(settings, new FileArchiver(settings), Handle);
await watcher.RunAsync(cts.Token);
Log.Info("Stopped.");
return 0;

// ---------------------------------------------------------------------------------------------

static void PrintTable(IReadOnlyList<CalypsoMeasurement> rows)
{
    Console.WriteLine($"{"Id",4}  {"Machine",-8} {"DMC",-36} {"Start (T3)",-19}  {"End (T4)",-19}  {"Duration",8}  Status");
    Console.WriteLine(new string('-', 120));
    foreach (var m in rows)
        Console.WriteLine($"{m.Id,4}  {m.MachineNumber,-8} {m.DmcCode,-36} {m.StartedAt,-19:yyyy-MM-dd HH:mm:ss}  {m.FinishedAt,-19:yyyy-MM-dd HH:mm:ss}  {m.Duration,8:hh\\:mm\\:ss}  {m.Status}");
    Console.WriteLine($"{rows.Count} measurement(s)");
}

static void CreateTestFiles(WatchFolder folder)
{
    Directory.CreateDirectory(folder.Path);
    var machine = folder.MachineNumber ?? "192161";
    var dmc = $"99999900000000000000z{DateTime.Now:yyMMddHHmmss}00";       // fictive DMC
    var start = DateTime.Now.AddMinutes(-6);
    var end = DateTime.Now;
    File.WriteAllText(Path.Combine(folder.Path, dmc + "start.txt"), $"{start:HH:mm:ss}\t{machine}\r\n");
    File.WriteAllText(Path.Combine(folder.Path, dmc + "end.txt"), $"{end:HH:mm:ss}\t{machine}\r\n");
    Console.WriteLine($"Created {dmc}start.txt and {dmc}end.txt in {folder.Path}");
}
