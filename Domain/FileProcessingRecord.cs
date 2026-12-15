namespace ZeissFileWatcher.Domain;

/// <summary>
/// Durable record that a specific source file version was handled (FileProcessingLog table).
/// The fingerprint (file name + content hash) makes processing idempotent across restarts: a file that is
/// seen again with the same content is skipped; if CALYPSO overwrites it with new content (same DMC measured
/// again), the fingerprint changes and it is processed as a new event.
/// </summary>
public sealed class FileProcessingRecord
{
    public int Id { get; private set; }
    public string SourceFileName { get; private set; } = string.Empty;
    public string SourceFilePath { get; private set; } = string.Empty;
    public string FileFingerprint { get; private set; } = string.Empty;
    public DateTime DetectedAt { get; private set; }
    public DateTime ProcessedAt { get; private set; }
    public FileProcessingStatus Status { get; private set; }
    public string? ErrorMessage { get; private set; }
    public int? MeasurementEventId { get; private set; }
    public MeasurementEvent? MeasurementEvent { get; private set; }

    private FileProcessingRecord() { }   // EF Core

    public FileProcessingRecord(string sourceFileName, string sourceFilePath, string fileFingerprint, DateTime detectedAt,
        DateTime processedAt, FileProcessingStatus status, string? errorMessage = null, MeasurementEvent? measurementEvent = null)
    {
        SourceFileName = sourceFileName;
        SourceFilePath = sourceFilePath;
        FileFingerprint = fileFingerprint;
        DetectedAt = detectedAt;
        ProcessedAt = processedAt;
        Status = status;
        ErrorMessage = errorMessage is { Length: > 2000 } ? errorMessage[..2000] : errorMessage;
        MeasurementEvent = measurementEvent;
    }
}
