using System.Text;

namespace ZeissFileWatcher.Infrastructure;

/// <summary>Minimal log: console (coloured) + one log file per day. Logging problems never stop the app.</summary>
public static class Log
{
    private static readonly object Gate = new();
    private static string? _folder;

    public static void Configure(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return;
        try { Directory.CreateDirectory(folder); _folder = folder; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Warn($"Log folder not usable ({folder}): {ex.Message}"); }
    }

    public static void Info(string message) => Write("INF", message, null);
    public static void Warn(string message) => Write("WRN", message, ConsoleColor.Yellow);
    public static void Error(string message) => Write("ERR", message, ConsoleColor.Red);

    /// <summary>Plain console output (no timestamp), also written to the log file.</summary>
    public static void Block(string text)
    {
        lock (Gate)
        {
            Console.WriteLine(text);
            AppendToFile(text);
        }
    }

    private static void Write(string level, string message, ConsoleColor? color)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}";
        lock (Gate)
        {
            var previous = Console.ForegroundColor;
            if (color is { } c) Console.ForegroundColor = c;
            Console.WriteLine(line);
            Console.ForegroundColor = previous;
            AppendToFile(line);
        }
    }

    private static void AppendToFile(string text)
    {
        if (_folder is null) return;
        try { File.AppendAllText(Path.Combine(_folder, $"watcher-{DateTime.Now:yyyy-MM-dd}.log"), text + Environment.NewLine, Encoding.UTF8); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* console still works */ }
    }
}
