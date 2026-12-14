using System.Globalization;

namespace ZeissFileWatcher;

/// <summary>
/// Parses CALYPSO measurement files.
///
///   File name: {DMC}start.txt or {DMC}end.txt   e.g. 45320306810000000000z09052314150853start.txt
///   Content:   HH:mm:ss[TAB]machine              e.g. 14:33:51	192161
///
/// Fields may be separated by a TAB or by any number of spaces (real CALYPSO files have been seen with both).
/// </summary>
public static class MeasurementFileParser
{
    private const string StartSuffix = "start.txt";
    private const string EndSuffix = "end.txt";
    private const string TimeFormat = "HH:mm:ss";

    /// <summary>
    /// Reads the DMC code and event type from a file name. Returns false for any other file
    /// (e.g. "notes.txt", or "start.txt" with no DMC in front of it).
    /// </summary>
    public static bool TryParseFileName(string fileName, out string dmcCode, out MeasurementEventType eventType)
    {
        // "start" is checked first, so "...start.txt" is never mistaken for "...end.txt".
        foreach (var (suffix, type) in new[] { (StartSuffix, MeasurementEventType.Start), (EndSuffix, MeasurementEventType.End) })
        {
            if (fileName.Length > suffix.Length && fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                dmcCode = fileName[..^suffix.Length].Trim();
                eventType = type;
                return dmcCode.Length > 0;
            }
        }

        dmcCode = string.Empty;
        eventType = default;
        return false;
    }

    /// <summary>
    /// Reads the measurement time and machine number from the file content (first non-empty line).
    /// Returns an error message instead of throwing, so an incomplete file can simply be retried.
    /// </summary>
    public static bool TryParseContent(string content, out TimeOnly time, out string machineNumber, out string error)
    {
        time = default;
        machineNumber = string.Empty;

        var line = content
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault(l => l.Length > 0);

        if (line is null)
        {
            error = "File is empty.";
            return false;
        }

        // null separator = split on any whitespace (TAB or spaces), ignoring repeated separators.
        var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length < 2)
        {
            error = $"Expected 2 fields (time, machine), found {fields.Length}: '{line}'";
            return false;
        }

        if (!TimeOnly.TryParseExact(fields[0], TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
        {
            error = $"Invalid time '{fields[0]}' (expected {TimeFormat}).";
            return false;
        }

        machineNumber = fields[1];   // kept as a string: may contain leading zeros or letters
        error = string.Empty;
        return true;
    }
}
