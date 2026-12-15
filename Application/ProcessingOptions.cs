namespace ZeissFileWatcher.Application;

/// <summary>Which file timestamp is the reference for the calendar date.</summary>
public enum DateReferenceSource
{
    /// <summary>Last-write time (default). Kept when a file is copied, so it stays close to the actual event.</summary>
    LastWriteTime,

    /// <summary>Creation time. Changes when a file is copied – only useful if files are written directly to the share.</summary>
    CreationTime
}

public sealed class DateResolutionOptions
{
    public DateReferenceSource Source { get; set; } = DateReferenceSource.LastWriteTime;

    /// <summary>
    /// If the CALYPSO time and the file timestamp are further apart than this, the date is flagged as unreliable
    /// (e.g. the file was copied or touched later). Must be validated against real CALYPSO behaviour.
    /// </summary>
    public TimeSpan MaxDeviation { get; set; } = TimeSpan.FromMinutes(15);
}

/// <summary>"Processing" section of appsettings.json.</summary>
public sealed class ProcessingOptions
{
    public const string SectionName = "Processing";

    /// <summary>A START and an END further apart than this are never paired; running measurements older than this become Incomplete.</summary>
    public TimeSpan MaxMeasurementDuration { get; set; } = TimeSpan.FromHours(12);

    public DateResolutionOptions DateResolution { get; set; } = new();
}
