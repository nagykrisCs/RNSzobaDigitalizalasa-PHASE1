namespace ZeissFileWatcher.Domain;

/// <summary>
/// The full date-time of an event, reconstructed from the CALYPSO time (HH:mm:ss) and a reference date-time
/// (normally the file's last-write time). Keeps everything needed to troubleshoot it later.
/// </summary>
/// <param name="RawTime">The time exactly as written by CALYPSO.</param>
/// <param name="Value">The resolved date-time, or null if it could not be determined.</param>
/// <param name="Method">Which source the date came from.</param>
/// <param name="ReferenceTime">The file timestamp used as reference (null for ExplicitInFile / Unresolved).</param>
/// <param name="Deviation">Resolved value minus reference. Small = the file was written right at the event.</param>
/// <param name="IsReliable">False if the deviation exceeds the tolerance – the date is then only a best guess.</param>
public sealed record ResolvedTimestamp(
    TimeOnly RawTime,
    DateTime? Value,
    DateResolutionMethod Method,
    DateTime? ReferenceTime,
    TimeSpan? Deviation,
    bool IsReliable,
    string? Note = null);
