using ZeissFileWatcher.Domain;
using ZeissFileWatcher.Infrastructure.Configuration;

namespace ZeissFileWatcher.Infrastructure.Hosting;

/// <summary>Helpers for the command line: sample CALYPSO files and a simple table print-out.</summary>
public static class TestFiles
{
    /// <summary>Writes a fictive START (6 min ago) and END (now) in the CALYPSO format.</summary>
    public static void CreatePair(WatchFolder folder)
    {
        Directory.CreateDirectory(folder.Path);
        var machine = folder.MachineNumber ?? "192161";
        var dmc = $"99999900000000000000z{DateTime.Now:yyMMddHHmmss}00";   // fictive DMC
        var start = DateTime.Now.AddMinutes(-6);
        var end = DateTime.Now;
        var startFile = Path.Combine(folder.Path, dmc + "start.txt");
        var endFile = Path.Combine(folder.Path, dmc + "end.txt");
        File.WriteAllText(startFile, $"{start:HH:mm:ss}\t{machine}\r\n");
        File.SetLastWriteTime(startFile, start);   // as if CALYPSO had written it at the START
        File.WriteAllText(endFile, $"{end:HH:mm:ss}\t{machine}\r\n");
        Console.WriteLine($"Created {Path.GetFileName(startFile)} and {Path.GetFileName(endFile)} in {folder.Path}");
    }

    public static void PrintTable(IReadOnlyList<Measurement> rows)
    {
        Console.WriteLine($"{"Id",5}  {"Machine",-8} {"DMC",-36} {"Start",-19}  {"End",-19}  {"Duration",8}  {"Status",-15} Review");
        Console.WriteLine(new string('-', 130));
        foreach (var m in rows.OrderBy(r => r.Id))
            Console.WriteLine($"{m.Id,5}  {m.MachineNumber,-8} {m.DmcId,-36} {m.StartedAt,-19:yyyy-MM-dd HH:mm:ss}  {m.FinishedAt,-19:yyyy-MM-dd HH:mm:ss}  " +
                              $"{(m.ActualDurationSeconds is { } s ? TimeSpan.FromSeconds(s).ToString(@"hh\:mm\:ss") : ""),8}  {m.Status,-15} {(m.RequiresReview ? "YES: " + m.ReviewReason : "")}");
        Console.WriteLine($"{rows.Count} measurement(s)");
    }
}
