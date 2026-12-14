using System.Globalization;
using ZeissFileWatcher.Domain;

namespace ZeissFileWatcher.Infrastructure.Files;

/// <summary>
/// Reads CALYPSO measurement files.
///
///   File name: {DMC}start.txt or {DMC}end.txt     e.g. 45320306810000000000z09052314150853start.txt
///   Content:   [date] time  machine               e.g. "14:33:51	192161"  or  "2026-12-14 14:33:51	192161"
///
/// Fields may be separated by TABs or spaces. The date is optional (the exact format is still being decided):
/// if the file only has a time, the date is taken from the file's last-modified time (the closest day, so a
/// measurement around midnight still gets the right date). The machine number is optional in the file if the
/// folder has a machine number configured.
/// </summary>
public static class CalypsoFileParser
{
    private const string StartSuffix = "start.txt";
    private const string EndSuffix = "end.txt";

    private static readonly string[] DateTimeFormats =
        ["yyyy-MM-dd HH:mm:ss", "yyyy.MM.dd HH:mm:ss", "yyyy.MM.dd. HH:mm:ss", "yyyy-MM-ddTHH:mm:ss", "dd.MM.yyyy HH:mm:ss"];
    private static readonly string[] TimeFormats = ["HH:mm:ss", "H:mm:ss"];

    /// <summary>DMC and kind from the file name; false for any other file.</summary>
    public static bool TryParseFileName(string fileName, out string dmcCode, out MeasurementEventKind kind)
    {
        // "start" first, so "...start.txt" is never taken for "...end.txt".
        foreach (var (suffix, k) in new[] { (StartSuffix, MeasurementEventKind.Start), (EndSuffix, MeasurementEventKind.End) })
        {
            if (fileName.Length > suffix.Length && fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                dmcCode = fileName[..^suffix.Length].Trim();
                kind = k;
                return dmcCode.Length > 0;
            }
        }
        dmcCode = string.Empty;
        kind = default;
        return false;
    }

    /// <summary>Parses the content. Returns an error message instead of throwing, so an incomplete file can be retried.</summary>
    public static bool TryParse(string fileName, string content, DateTime fileLastWriteTime, string? folderMachineNumber,
        out MeasurementFileEvent? result, out string error)
    {
        result = null;
        if (!TryParseFileName(fileName, out var dmc, out var kind))
        {
            error = "Not a start/end file.";
            return false;
        }

        var line = content.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                          .FirstOrDefault(l => l.Length > 0);
        if (line is null)
        {
            error = "File is empty.";
            return false;
        }

        var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        DateTime timestamp;
        bool dateInferred;
        int machineIndex;

        if (fields.Length >= 2 && DateTime.TryParseExact($"{fields[0]} {fields[1]}", DateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var full))
        {
            timestamp = full; dateInferred = false; machineIndex = 2;          // "2026-12-14 14:33:51 192161"
        }
        else if (DateTime.TryParseExact(fields[0], DateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out full))
        {
            timestamp = full; dateInferred = false; machineIndex = 1;          // "2026-12-14T14:33:51 192161"
        }
        else if (TimeOnly.TryParseExact(fields[0], TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            timestamp = ClosestDate(time, fileLastWriteTime); dateInferred = true; machineIndex = 1;   // "14:33:51 192161"
        }
        else
        {
            error = $"No valid time or date-time at the start of the line: '{line}'";
            return false;
        }

        var machine = fields.Length > machineIndex ? fields[machineIndex] : folderMachineNumber;
        if (string.IsNullOrWhiteSpace(machine))
        {
            error = $"No machine number in the file and none configured for its folder: '{line}'";
            return false;
        }

        result = new MeasurementFileEvent(dmc, kind, timestamp, machine.Trim(), fileName, dateInferred);
        error = string.Empty;
        return true;
    }

    /// <summary>
    /// The day (yesterday / today / tomorrow of the file time) on which this time is closest to the file time.
    /// All times are stored as plain local factory time (no time zone), like the existing database.
    /// </summary>
    private static DateTime ClosestDate(TimeOnly time, DateTime fileLastWriteTime)
    {
        var reference = DateTime.SpecifyKind(fileLastWriteTime, DateTimeKind.Unspecified);
        return new[] { -1, 0, 1 }
            .Select(d => reference.Date.AddDays(d) + time.ToTimeSpan())
            .MinBy(candidate => (candidate - reference).Duration());
    }
}
