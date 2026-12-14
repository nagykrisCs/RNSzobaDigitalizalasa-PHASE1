using ZeissFileWatcher;

// ---------------------------------------------------------------------------------------------
// ZEISS CALYPSO file watcher – prototype.
//
//   dotnet run                      watches C:\ZeissTest
//   dotnet run -- "D:\Other\Folder" watches another folder
//
// Stops with Ctrl+C. Source files are only read, never modified or deleted.
// ---------------------------------------------------------------------------------------------

const string DefaultDirectory = @"C:\ZeissTest";

var directory = args.Length > 0 ? args[0] : DefaultDirectory;

using var watcher = new MeasurementFileWatcher(directory);
using var cts = new CancellationTokenSource();
var consoleLock = new object();

Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;   // shut down cleanly instead of killing the process
    cts.Cancel();
};

watcher.MeasurementDetected += measurement =>
{
    lock (consoleLock)
    {
        Console.WriteLine("New measurement event detected");
        Console.WriteLine($"DMC: {measurement.DmcCode}");
        Console.WriteLine($"Event: {measurement.EventType.ToString().ToUpperInvariant()}");
        Console.WriteLine($"Time: {measurement.Time:HH:mm:ss}");
        Console.WriteLine($"Machine: {measurement.MachineNumber}");
        Console.WriteLine();
    }
};

watcher.Warning += message =>
{
    lock (consoleLock)
    {
        var previous = Console.ForegroundColor;
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine($"[warning] {message}");
        Console.ForegroundColor = previous;
    }
};

Console.WriteLine($"Watching {watcher.Directory} for *start.txt and *end.txt files. Press Ctrl+C to stop.");
Console.WriteLine();

try
{
    await watcher.RunAsync(cts.Token);
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
{
    Console.Error.WriteLine($"Cannot watch '{directory}': {ex.Message}");
    return 1;
}

Console.WriteLine("Stopped.");
return 0;
