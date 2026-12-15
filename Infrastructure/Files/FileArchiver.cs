using ZeissFileWatcher.Infrastructure.Configuration;

namespace ZeissFileWatcher.Infrastructure.Files;

/// <summary>
/// Moves processed files out of the watched folders – only ever AFTER the data was saved.
///   Archive: ArchiveFolder\{machine}\{yyyy-MM-dd}\{file name}
///   Invalid files: ArchiveFolder\_errors\{file name} + a .reason.txt next to it
/// Failures (e.g. no permission on the network share) are reported, never thrown: the data is already saved.
/// </summary>
public sealed class FileArchiver(AppSettings settings)
{
    /// <returns>A short description for the console ("archived → …", "kept", "deleted"), or null if it failed.</returns>
    public string? AfterSuccess(string path, string machineNumber, DateTime timestamp)
    {
        try
        {
            switch (settings.AfterProcessing)
            {
                case AfterProcessingAction.Keep:
                    return "kept in place";
                case AfterProcessingAction.Delete:
                    File.Delete(path);
                    return "deleted";
                default:
                    var target = Path.Combine(settings.ArchiveFolder, Safe(machineNumber), timestamp.ToString("yyyy-MM-dd"));
                    return "archived → " + MoveInto(path, target);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Data saved, but {Path.GetFileName(path)} could not be {settings.AfterProcessing.ToString().ToLowerInvariant()}d: {ex.Message}");
            return null;
        }
    }

    /// <summary>Invalid file: moved aside (Archive/Delete mode) so it does not block the folder; kept in Keep mode.</summary>
    public void AfterFailure(string path, string reason)
    {
        if (settings.AfterProcessing == AfterProcessingAction.Keep) return;
        try
        {
            var moved = MoveInto(path, Path.Combine(settings.ArchiveFolder, "_errors"));
            File.WriteAllText(moved + ".reason.txt", reason);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Invalid file {Path.GetFileName(path)} could not be moved to the error folder: {ex.Message}");
        }
    }

    private static string MoveInto(string path, string folder)
    {
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, Path.GetFileName(path));
        if (File.Exists(target))   // same DMC measured again → keep both copies
            target = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(path)}_{DateTime.Now:HHmmssfff}{Path.GetExtension(path)}");
        File.Move(path, target);
        return target;
    }

    private static string Safe(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name;
    }
}
