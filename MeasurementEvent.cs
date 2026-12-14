namespace ZeissFileWatcher;

/// <summary>The kind of CALYPSO event, taken from the file name suffix.</summary>
public enum MeasurementEventType
{
    Start,
    End
}

/// <summary>One parsed CALYPSO file: DMC and event type from the file name, time and machine from the content.</summary>
public sealed record MeasurementEvent(
    string DmcCode,
    MeasurementEventType EventType,
    TimeOnly Time,
    string MachineNumber,
    string FilePath);
