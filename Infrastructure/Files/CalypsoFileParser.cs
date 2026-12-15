using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ZeissFileWatcher.Domain;

namespace ZeissFileWatcher.Infrastructure.Files;

/// <summary>What the content of a CALYPSO file says (no interpretation – the date is resolved later).</summary>
public sealed record ParsedContent(TimeOnly RawTime, DateTime? ExplicitDateTime, string MachineNumber);

/// <summary>
/// Reads CALYPSO measurement files.
///
///   File name: {DMC}start.txt / {DMC}end.txt      e.g. 45320306810000000000z09052314150853start.txt
///   Content:   HH:mm:ss[TAB]machine               e.g. "14:33:51	192161"
///
/// TABs or spaces are accepted as separators (real files have been seen with both). A full date-time at the start
/// of the line is also accepted, in case CALYPSO can export it later. The machine number may come from the folder
/// configuration if a file has none.
/// </summary>
public static class CalypsoFileParser
{
    private const string StartSuffix = "start.txt";
    private const string EndSuffix = "end.txt";

    private static readonly string[] DateTimeFormats =
        ["yyyy-MM-dd HH:mm:ss", "yyyy.MM.dd HH:mm:ss", "yyyy.MM.dd. HH:mm:ss", "yyyy-MM-ddTHH:mm:ss", "dd.MM.yyyy HH:mm:ss"];
    private static readonly string[] TimeFormats = ["HH:mm:ss", "H:mm:ss"];

    /// <summary>DMC and event type from the file name; false for any other file.</summary>
    public static bool TryParseFileName(string fileName, out string dmcId, out MeasurementEventType type)
    {
        // "start" first, so "...start.txt" is never taken for "...end.txt".
        foreach (var (suffix, t) in new[] { (StartSuffix, MeasurementEventType.Start), (EndSuffix, MeasurementEventType.End) })
        {
            if (fileName.Length > suffix.Length && fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                dmcId = fileName[..^suffix.Length].Trim();
                type = t;
                return dmcId.Length > 0;
            }
        }
        dmcId = string.Empty;
        type = default;
        return false;
    }

    /// <summary>Parses the first non-empty line. Returns an error instead of throwing, so an incomplete file can be retried.</summary>
    public static bool TryParseContent(string content, string? folderMachineNumber, out ParsedContent? result, out string error)
    {
        result = null;
        var line = content.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                          .FirstOrDefault(l => l.Length > 0);
        if (line is null)
        {
            error = "File is empty.";
            return false;
        }

        var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        TimeOnly time;
        DateTime? explicitDateTime = null;
        int machineIndex;

        if (fields.Length >= 2 && DateTime.TryParseExact($"{fields[0]} {fields[1]}", DateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var full))
        {
            explicitDateTime = full; time = TimeOnly.FromDateTime(full); machineIndex = 2;
        }
        else if (DateTime.TryParseExact(fields[0], DateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out full))
        {
            explicitDateTime = full; time = TimeOnly.FromDateTime(full); machineIndex = 1;
        }
        else if (TimeOnly.TryParseExact(fields[0], TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
        {
            machineIndex = 1;
        }
        else
        {
            error = $"No valid time (HH:mm:ss) at the start of the line: '{line}'";
            return false;
        }

        var machine = fields.Length > machineIndex ? fields[machineIndex] : folderMachineNumber;
        if (string.IsNullOrWhiteSpace(machine))
        {
            error = $"No machine number in the file and none configured for its folder: '{line}'";
            return false;
        }

        result = new ParsedContent(time, explicitDateTime, machine.Trim());
        error = string.Empty;
        return true;
    }

    /// <summary>
    /// Identifies one file VERSION: file name + content. The same file seen again (restart, duplicate notification,
    /// touched without change) has the same fingerprint; overwritten with new content (DMC measured again) it differs.
    /// </summary>
    public static string Fingerprint(string fileName, byte[] content)
    {
        var name = Encoding.UTF8.GetBytes(fileName.ToLowerInvariant() + "\n");
        return Convert.ToHexString(SHA256.HashData([.. name, .. content]));
    }
}
