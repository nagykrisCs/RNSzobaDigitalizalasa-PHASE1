namespace ZeissFileWatcher.Domain;

/// <summary>Which CALYPSO file: {DMC}start.txt or {DMC}end.txt.</summary>
public enum MeasurementEventType
{
    Start = 1,
    End = 2
}

/// <summary>Lifecycle of one measurement cycle.</summary>
public enum MeasurementStatus
{
    /// <summary>An END exists, its START has not (yet) been received.</summary>
    WaitingForStart = 1,

    /// <summary>START received, END not yet.</summary>
    InProgress = 2,

    /// <summary>START and END received; duration calculated.</summary>
    Completed = 3,

    /// <summary>START without END: a newer START replaced it, or no END arrived within the maximum duration.</summary>
    Incomplete = 4
}

/// <summary>What happened to one stored START/END event.</summary>
public enum EventProcessingStatus
{
    /// <summary>Linked to a measurement.</summary>
    Matched = 1,

    /// <summary>Stored, not linked (e.g. the date could not be determined).</summary>
    Unmatched = 2,

    /// <summary>Stored and linked, but the pairing or the date needs a human check (see Note).</summary>
    NeedsReview = 3
}

/// <summary>How the calendar date of an event was determined (CALYPSO only writes HH:mm:ss).</summary>
public enum DateResolutionMethod
{
    /// <summary>The file itself contained a full date and time.</summary>
    ExplicitInFile = 1,

    /// <summary>Closest day to the file's last-write time (kept when a file is copied).</summary>
    FileLastWriteTime = 2,

    /// <summary>Closest day to the file's creation time.</summary>
    FileCreationTime = 3,

    /// <summary>No usable reference – the event is stored without a date.</summary>
    Unresolved = 4
}

/// <summary>Result of processing one source file version.</summary>
public enum FileProcessingStatus
{
    /// <summary>Content stored as a new event.</summary>
    Processed = 1,

    /// <summary>The same event was already stored (e.g. the file was re-written with identical data).</summary>
    Duplicate = 2,

    /// <summary>Content could not be parsed; not retried until the file changes.</summary>
    Invalid = 3
}
