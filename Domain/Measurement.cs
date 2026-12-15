namespace ZeissFileWatcher.Domain;

/// <summary>
/// One measurement cycle (START → END) of one part on one machine, with its actual duration.
///
/// The DMC is NOT unique: the same part can be measured several times, so every cycle has its own Id.
/// The rules below (end not before start, start/end set once, duration only from both CALYPSO timestamps)
/// are enforced here, independent of the database.
/// <see cref="RequiresReview"/> marks cycles that must not be trusted blindly (ambiguous pairing, uncertain date).
/// </summary>
public sealed class Measurement
{
    public int Id { get; private set; }
    public string DmcId { get; private set; } = string.Empty;
    public string MachineNumber { get; private set; } = string.Empty;

    /// <summary>
    /// Provisional link to the production table Parts.id (the registration). Not filled by the local prototype:
    /// the lookup rule (latest registration of this DMC checked in before the start) needs the real Parts table.
    /// </summary>
    public int? PartsId { get; private set; }

    public DateTime? StartedAt { get; private set; }
    public DateTime? FinishedAt { get; private set; }

    /// <summary>FinishedAt − StartedAt, from the CALYPSO timestamps (never from the time the file was read).</summary>
    public int? ActualDurationSeconds { get; private set; }

    public MeasurementStatus Status { get; private set; }
    public bool RequiresReview { get; private set; }
    public string? ReviewReason { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public List<MeasurementEvent> Events { get; private set; } = [];

    private Measurement() { }   // EF Core

    private Measurement(string dmcId, string machineNumber, DateTime now)
    {
        DmcId = dmcId;
        MachineNumber = machineNumber;
        CreatedAt = UpdatedAt = now;
    }

    public static Measurement FromStart(MeasurementEvent start, DateTime now)
    {
        var m = new Measurement(start.DmcId, start.MachineNumber, now)
        {
            StartedAt = start.ResolvedDateTime ?? throw new InvalidOperationException("A START without a date cannot open a measurement."),
            Status = MeasurementStatus.InProgress
        };
        m.Link(start);
        return m;
    }

    public static Measurement FromEndOnly(MeasurementEvent end, DateTime now)
    {
        var m = new Measurement(end.DmcId, end.MachineNumber, now)
        {
            FinishedAt = end.ResolvedDateTime ?? throw new InvalidOperationException("An END without a date cannot open a measurement."),
            Status = MeasurementStatus.WaitingForStart
        };
        m.Link(end);
        return m;
    }

    /// <summary>Adds the END to a started measurement (also to one marked Incomplete, if its END arrives late).</summary>
    public void Complete(MeasurementEvent end, DateTime now)
    {
        if (StartedAt is null || FinishedAt is not null)
            throw new InvalidOperationException($"Measurement {Id} cannot take an END (start {StartedAt}, end {FinishedAt}).");
        var t = end.ResolvedDateTime ?? throw new InvalidOperationException("END has no date.");
        if (t < StartedAt) throw new InvalidOperationException($"END {t:yyyy-MM-dd HH:mm:ss} is before START {StartedAt:yyyy-MM-dd HH:mm:ss}.");

        FinishedAt = t;
        Status = MeasurementStatus.Completed;
        Recalculate();
        Link(end);
        UpdatedAt = now;
    }

    /// <summary>Adds a START that was processed after its END (files handled out of order).</summary>
    public void AttachStart(MeasurementEvent start, DateTime now)
    {
        if (StartedAt is not null || FinishedAt is null)
            throw new InvalidOperationException($"Measurement {Id} is not waiting for a START.");
        var t = start.ResolvedDateTime ?? throw new InvalidOperationException("START has no date.");
        if (t > FinishedAt) throw new InvalidOperationException($"START {t:yyyy-MM-dd HH:mm:ss} is after END {FinishedAt:yyyy-MM-dd HH:mm:ss}.");

        StartedAt = t;
        Status = MeasurementStatus.Completed;
        Recalculate();
        Link(start);
        UpdatedAt = now;
    }

    /// <summary>START without END (a newer START came first, or no END within the maximum duration).</summary>
    public void MarkIncomplete(string reason, DateTime now)
    {
        if (Status != MeasurementStatus.InProgress) return;
        Status = MeasurementStatus.Incomplete;
        AddReason(reason);
        UpdatedAt = now;
    }

    /// <summary>Marks the cycle for a human check without changing its data.</summary>
    public void FlagForReview(string reason, DateTime now)
    {
        RequiresReview = true;
        AddReason(reason);
        UpdatedAt = now;
    }

    private void Link(MeasurementEvent e)
    {
        Events.Add(e);
        e.MarkMatched(this);
        if (!e.DateIsReliable) FlagForReview($"{e.EventType} date is uncertain ({e.DateResolutionMethod})", UpdatedAt);
    }

    private void Recalculate() =>
        ActualDurationSeconds = StartedAt is { } s && FinishedAt is { } f ? (int)Math.Round((f - s).TotalSeconds) : null;

    private void AddReason(string reason)
    {
        if (ReviewReason?.Contains(reason, StringComparison.Ordinal) == true) return;
        ReviewReason = string.IsNullOrEmpty(ReviewReason) ? reason : $"{ReviewReason} | {reason}";
        if (ReviewReason.Length > 1000) ReviewReason = ReviewReason[..1000];
    }
}
