using ZeissFileWatcher.Domain;

namespace ZeissFileWatcher.Application;

/// <summary>
/// One parsed CALYPSO file, handed from the file layer (Infrastructure) to the processing use case.
/// Contains only what was read from the file name, the content and the file system – no interpretation yet.
/// </summary>
public sealed record MeasurementFile(
    string DmcId,
    MeasurementEventType EventType,
    TimeOnly RawTime,
    DateTime? ExplicitDateTime,
    string MachineNumber,
    string SourceFileName,
    string SourceFilePath,
    string Fingerprint,
    DateTime? FileLastWriteTime,
    DateTime? FileCreationTime,
    DateTime DetectedAt);
