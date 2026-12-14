namespace ZeissFileWatcher.Domain;

/// <summary>State of one measurement row.</summary>
public enum MeasurementStatus
{
    /// <summary>Start received, end not yet (measurement running).</summary>
    Running,

    /// <summary>Start and end received.</summary>
    Completed,

    /// <summary>End received without a matching start (e.g. the start file was missing).</summary>
    EndWithoutStart,

    /// <summary>A newer start came on the same machine for the same DMC before any end (e.g. measurement aborted and restarted).</summary>
    StartWithoutEnd
}

/// <summary>
/// One row of the new measurement table: the automatic CALYPSO start (T3) and end (T4) of one measurement.
/// Linked to the existing registration data (T1, T2) by the DMC code.
///
/// The DMC is NOT unique here: the same part can be measured more than once, so every measurement gets its own Id.
/// The rules (end not before start, start/end set once) are enforced by the methods, so an invalid row cannot exist.
/// </summary>
public sealed class CalypsoMeasurement
{
    public int Id { get; private set; }
    public string DmcCode { get; }
    public string MachineNumber { get; }

    /// <summary>T3 – measurement start (from {DMC}start.txt).</summary>
    public DateTime? StartedAt { get; private set; }

    /// <summary>T4 – measurement end (from {DMC}end.txt).</summary>
    public DateTime? FinishedAt { get; private set; }

    public MeasurementStatus Status { get; private set; }
    public string? StartFile { get; private set; }
    public string? EndFile { get; private set; }
    public DateTime CreatedAt { get; }
    public DateTime UpdatedAt { get; private set; }

    /// <summary>T4 − T3, or null while one of them is missing.</summary>
    public TimeSpan? Duration => FinishedAt - StartedAt;

    private CalypsoMeasurement(string dmcCode, string machineNumber, DateTime createdAt)
    {
        if (string.IsNullOrWhiteSpace(dmcCode)) throw new ArgumentException("DMC code is required.", nameof(dmcCode));
        if (string.IsNullOrWhiteSpace(machineNumber)) throw new ArgumentException("Machine number is required.", nameof(machineNumber));
        DmcCode = dmcCode.Trim();
        MachineNumber = machineNumber.Trim();
        CreatedAt = UpdatedAt = createdAt;
    }

    /// <summary>A new measurement from a start file.</summary>
    public static CalypsoMeasurement FromStart(MeasurementFileEvent start, DateTime now) =>
        new(start.DmcCode, start.MachineNumber, now)
        {
            StartedAt = start.Timestamp, StartFile = start.FileName, Status = MeasurementStatus.Running
        };

    /// <summary>A measurement known only from its end file (no matching start).</summary>
    public static CalypsoMeasurement FromEndOnly(MeasurementFileEvent end, DateTime now) =>
        new(end.DmcCode, end.MachineNumber, now)
        {
            FinishedAt = end.Timestamp, EndFile = end.FileName, Status = MeasurementStatus.EndWithoutStart
        };

    /// <summary>Rebuilds a stored row (persistence layer only).</summary>
    public static CalypsoMeasurement Restore(int id, string dmcCode, string machineNumber, DateTime? startedAt, DateTime? finishedAt,
        MeasurementStatus status, string? startFile, string? endFile, DateTime createdAt, DateTime updatedAt) =>
        new(dmcCode, machineNumber, createdAt)
        {
            Id = id, StartedAt = startedAt, FinishedAt = finishedAt, Status = status,
            StartFile = startFile, EndFile = endFile, UpdatedAt = updatedAt
        };

    /// <summary>The Id is given by the store when the row is first saved; it can be set only once.</summary>
    public void AssignId(int id)
    {
        if (Id != 0) throw new InvalidOperationException($"Measurement already has id {Id}.");
        Id = id > 0 ? id : throw new ArgumentOutOfRangeException(nameof(id));
    }

    /// <summary>Closes a running measurement with its end file.</summary>
    public void Complete(MeasurementFileEvent end, DateTime now)
    {
        if (Status != MeasurementStatus.Running || StartedAt is null)
            throw new InvalidOperationException($"Measurement {Id} is not running.");
        if (end.Timestamp < StartedAt)
            throw new InvalidOperationException($"End ({end.Timestamp:yyyy-MM-dd HH:mm:ss}) is before start ({StartedAt:yyyy-MM-dd HH:mm:ss}).");

        FinishedAt = end.Timestamp;
        EndFile = end.FileName;
        Status = MeasurementStatus.Completed;
        UpdatedAt = now;
    }

    /// <summary>Adds a start that arrived after its end (files processed out of order).</summary>
    public void AddLateStart(MeasurementFileEvent start, DateTime now)
    {
        if (Status != MeasurementStatus.EndWithoutStart || FinishedAt is null)
            throw new InvalidOperationException($"Measurement {Id} is not waiting for a start.");
        if (start.Timestamp > FinishedAt)
            throw new InvalidOperationException("Start is after end.");

        StartedAt = start.Timestamp;
        StartFile = start.FileName;
        Status = MeasurementStatus.Completed;
        UpdatedAt = now;
    }

    /// <summary>A newer start replaced this one before any end arrived.</summary>
    public void MarkStartWithoutEnd(DateTime now)
    {
        if (Status != MeasurementStatus.Running) return;
        Status = MeasurementStatus.StartWithoutEnd;
        UpdatedAt = now;
    }
}
