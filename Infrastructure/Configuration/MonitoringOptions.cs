namespace ZeissFileWatcher.Infrastructure.Configuration;

/// <summary>What happens to a TXT file after its data was saved in the database.</summary>
public enum AfterProcessingAction
{
    /// <summary>Leave it (default). Safe until it is confirmed that CALYPSO allows moving/deleting its files.</summary>
    Keep,

    /// <summary>Move it to ArchiveFolder\{machine}\{date}\.</summary>
    Archive,

    /// <summary>Delete it.</summary>
    Delete
}

/// <summary>One watched folder (normally one per measuring machine).</summary>
public sealed class WatchFolder
{
    public string Path { get; set; } = string.Empty;

    /// <summary>Used only when a file contains no machine number. Optional.</summary>
    public string? MachineNumber { get; set; }
}

/// <summary>"Monitoring" section of appsettings.json.</summary>
public sealed class MonitoringOptions
{
    public const string SectionName = "Monitoring";

    public List<WatchFolder> Folders { get; set; } = [];

    public AfterProcessingAction AfterProcessing { get; set; } = AfterProcessingAction.Keep;
    public string ArchiveFolder { get; set; } = string.Empty;

    /// <summary>Safety net next to the FileSystemWatcher (it can miss events, especially on network shares).</summary>
    public TimeSpan RescanInterval { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Locked / empty / half-written files are retried this often …</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>… and this many times, before the content is treated as invalid.</summary>
    public int MaxReadAttempts { get; set; } = 20;

    /// <summary>After a database error, processing pauses this long before retrying.</summary>
    public TimeSpan PauseAfterStorageError { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>How often running measurements without END are checked (see Processing:MaxMeasurementDuration).</summary>
    public TimeSpan StaleCheckInterval { get; set; } = TimeSpan.FromMinutes(5);
}
