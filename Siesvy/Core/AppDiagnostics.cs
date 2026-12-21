namespace Siesvy.Core;

internal static class AppDiagnostics
{
    private static readonly object Gate = new();

    public static string LogPath
    {
        get
        {
            var localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var directory = string.IsNullOrWhiteSpace(localData)
                ? AppContext.BaseDirectory
                : Path.Combine(localData, "Siesvy");
            return Path.Combine(directory, "app.log");
        }
    }

    public static void Write(string message, Exception? exception = null)
    {
        var detail = exception is null ? string.Empty : Environment.NewLine + exception;
        var entry = $"[{DateTimeOffset.UtcNow:O}] {message}{detail}{Environment.NewLine}";
        try { Append(LogPath, entry); }
        catch
        {
            try { Append(Path.Combine(Path.GetTempPath(), "Siesvy", "app.log"), entry); }
            catch { }
        }
    }

    private static void Append(string path, string entry)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        lock (Gate) File.AppendAllText(path, entry);
    }
}
