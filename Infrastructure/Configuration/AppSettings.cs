using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZeissFileWatcher.Infrastructure.Configuration;

/// <summary>What happens to a TXT file after its data was saved successfully.</summary>
public enum AfterProcessingAction
{
    /// <summary>Move it to ArchiveFolder\{machine}\{date}\ (default).</summary>
    Archive,

    /// <summary>Leave it where it is (testing only: it will be read again after every restart, then skipped as duplicate).</summary>
    Keep,

    /// <summary>Delete it.</summary>
    Delete
}

/// <summary>One watched folder = one machine.</summary>
public sealed class WatchFolder
{
    public string Path { get; init; } = string.Empty;

    /// <summary>Used when the file itself contains no machine number. Optional.</summary>
    public string? MachineNumber { get; init; }
}

/// <summary>appsettings.json – read with System.Text.Json (built into .NET, no NuGet).</summary>
public sealed class AppSettings
{
    public List<WatchFolder> Folders { get; init; } = [];
    public AfterProcessingAction AfterProcessing { get; init; } = AfterProcessingAction.Archive;
    public string ArchiveFolder { get; init; } = @"C:\ZeissTest\Archive";

    /// <summary>The local "database" of the prototype (later replaced by the MS SQL table).</summary>
    public string DataFile { get; init; } = @"C:\ZeissTest\Data\measurements.json";

    /// <summary>Log file folder (one file per day). Empty = console only.</summary>
    public string LogFolder { get; init; } = @"C:\ZeissTest\Logs";

    /// <summary>An end is never paired with a start older than this.</summary>
    public TimeSpan MaxMeasurementDuration { get; init; } = TimeSpan.FromHours(12);

    /// <summary>Safety net next to the FileSystemWatcher: how often every folder is checked.</summary>
    public TimeSpan RescanInterval { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Locked / empty / half-written files are retried this often …</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>… and this many times, before the file is treated as invalid.</summary>
    public int MaxReadAttempts { get; init; } = 20;

    public static AppSettings Load(string path)
    {
        using var stream = File.OpenRead(path);
        var settings = JsonSerializer.Deserialize<AppSettings>(stream, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            Converters = { new JsonStringEnumConverter() }
        }) ?? throw new InvalidDataException($"Empty settings file: {path}");

        if (settings.Folders.Count == 0 || settings.Folders.Any(f => string.IsNullOrWhiteSpace(f.Path)))
            throw new InvalidDataException("appsettings.json: at least one folder with a \"Path\" is required under \"Folders\".");
        return settings;
    }
}
