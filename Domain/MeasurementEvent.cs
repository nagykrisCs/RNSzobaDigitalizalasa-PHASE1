namespace ZeissFileWatcher.Domain;

/// <summary>
/// One raw START or END event, exactly as read from a CALYPSO file, plus how its date was resolved.
/// Kept separately from <see cref="Measurement"/> so the original data is always available for debugging,
/// reconciliation and auditing, even if the pairing turns out to be wrong.
/// </summary>
public sealed class MeasurementEvent
{
    public int Id { get; private set; }
    public int? MeasurementId { get; private set; }
    public Measurement? Measurement { get; private set; }

    public string DmcId { get; private set; } = string.Empty;
    public string MachineNumber { get; private set; } = string.Empty;
    public MeasurementEventType EventType { get; private set; }

    /// <summary>The time exactly as CALYPSO wrote it.</summary>
    public TimeOnly RawTime { get; private set; }

    /// <summary>Full date-time used for matching and durations; null if the date could not be determined.</summary>
    public DateTime? ResolvedDateTime { get; private set; }
    public DateResolutionMethod DateResolutionMethod { get; private set; }
    public DateTime? DateReferenceTime { get; private set; }
    public int? DateDeviationSeconds { get; private set; }
    public bool DateIsReliable { get; private set; }

    public string SourceFileName { get; private set; } = string.Empty;
    public string SourceFilePath { get; private set; } = string.Empty;
    public string FileFingerprint { get; private set; } = string.Empty;

    /// <summary>When the application first saw the file (NOT the measurement time).</summary>
    public DateTime DetectedAt { get; private set; }
    public DateTime ProcessedAt { get; private set; }

    public EventProcessingStatus ProcessingStatus { get; private set; }
    public string? Note { get; private set; }

    private MeasurementEvent() { }   // EF Core

    public MeasurementEvent(string dmcId, string machineNumber, MeasurementEventType eventType, ResolvedTimestamp timestamp,
        string sourceFileName, string sourceFilePath, string fileFingerprint, DateTime detectedAt, DateTime processedAt)
    {
        DmcId = Require(dmcId, nameof(dmcId));
        MachineNumber = Require(machineNumber, nameof(machineNumber));
        EventType = eventType;
        RawTime = timestamp.RawTime;
        ResolvedDateTime = timestamp.Value;
        DateResolutionMethod = timestamp.Method;
        DateReferenceTime = timestamp.ReferenceTime;
        DateDeviationSeconds = timestamp.Deviation is { } d ? (int)Math.Round(d.TotalSeconds) : null;
        DateIsReliable = timestamp.IsReliable;
        SourceFileName = Require(sourceFileName, nameof(sourceFileName));
        SourceFilePath = sourceFilePath;
        FileFingerprint = Require(fileFingerprint, nameof(fileFingerprint));
        DetectedAt = detectedAt;
        ProcessedAt = processedAt;
        ProcessingStatus = EventProcessingStatus.Unmatched;
        Note = timestamp.Note;
    }

    public void MarkMatched(Measurement measurement)
    {
        Measurement = measurement;
        MeasurementId = measurement.Id == 0 ? null : measurement.Id;   // EF fills it on save for new measurements
        ProcessingStatus = DateIsReliable ? EventProcessingStatus.Matched : EventProcessingStatus.NeedsReview;
    }

    public void MarkNeedsReview(string reason, Measurement? measurement = null)
    {
        if (measurement is not null)
        {
            Measurement = measurement;
            MeasurementId = measurement.Id == 0 ? null : measurement.Id;
        }
        ProcessingStatus = EventProcessingStatus.NeedsReview;
        AddNote(reason);
    }

    public void AddNote(string note) => Note = string.IsNullOrEmpty(Note) ? note : $"{Note} | {note}";

    private static string Require(string value, string name) =>
        string.IsNullOrWhiteSpace(value) ? throw new ArgumentException($"{name} is required.", name) : value.Trim();
}
