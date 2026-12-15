using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ZeissFileWatcher.Infrastructure.Configuration;

namespace ZeissFileWatcher.Infrastructure.Files;

/// <summary>
/// Handles a source file AFTER its data was durably stored. Default: Keep (nothing happens) – moving or deleting
/// CALYPSO's files must first be confirmed as allowed. Failures (e.g. no permission on a share) are logged, never
/// thrown: the data is already safe in the database.
///   Archive: ArchiveFolder\{machine}\{yyyy-MM-dd}\{file}       Invalid files: ArchiveFolder\_errors\{file} + .reason.txt
/// </summary>
public sealed class FileArchiver(IOptions<MonitoringOptions> options, ILogger<FileArchiver> logger)
{
    private readonly MonitoringOptions _options = options.Value;

    /// <returns>Short description for the log, or null if nothing was done.</returns>
    public string? AfterSuccess(string path, string machineNumber, DateTime? eventTime)
    {
        try
        {
            switch (_options.AfterProcessing)
            {
                case AfterProcessingAction.Delete:
                    File.Delete(path);
                    return "deleted";
                case AfterProcessingAction.Archive:
                    var day = (eventTime ?? DateTime.Now).ToString("yyyy-MM-dd");
                    return "archived → " + MoveInto(path, Path.Combine(_options.ArchiveFolder, Safe(machineNumber), day));
                default:
                    return null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Data saved, but {File} could not be {Action}d: {Message}", Path.GetFileName(path), _options.AfterProcessing.ToString().ToLowerInvariant(), ex.Message);
            return null;
        }
    }

    public void AfterInvalid(string path, string reason)
    {
        if (_options.AfterProcessing == AfterProcessingAction.Keep) return;
        try
        {
            var moved = MoveInto(path, Path.Combine(_options.ArchiveFolder, "_errors"));
            File.WriteAllText(moved + ".reason.txt", reason);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Invalid file {File} could not be moved to the error folder: {Message}", Path.GetFileName(path), ex.Message);
        }
    }

    private static string MoveInto(string path, string folder)
    {
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, Path.GetFileName(path));
        if (File.Exists(target))   // same DMC measured again → keep both copies
            target = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(path)}_{DateTime.Now:yyyyMMddHHmmssfff}{Path.GetExtension(path)}");
        File.Move(path, target);
        return target;
    }

    private static string Safe(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name;
    }
}
