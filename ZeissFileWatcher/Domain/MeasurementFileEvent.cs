namespace ZeissFileWatcher.Domain;

/// <summary>Which CALYPSO file it was: {DMC}start.txt or {DMC}end.txt.</summary>
public enum MeasurementEventKind
{
    Start,
    End
}

/// <summary>
/// One parsed CALYPSO file: DMC and kind from the file name, timestamp and machine from the content.
/// <paramref name="DateWasInferred"/> is true when the file only contained a time and the date was taken
/// from the file's last-modified time.
/// </summary>
public sealed record MeasurementFileEvent(
    string DmcCode,
    MeasurementEventKind Kind,
    DateTime Timestamp,
    string MachineNumber,
    string FileName,
    bool DateWasInferred);
