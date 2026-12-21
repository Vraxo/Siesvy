namespace Siesvy.RecentFiles;

public static class LastOpenedDocumentStore
{
    private const string FileName = "last-opened.txt";

    public static string? Load(string preferencesDirectory)
    {
        try
        {
            var preferencePath = Path.Combine(preferencesDirectory, FileName);
            if (!File.Exists(preferencePath)) return null;

            var documentPath = File.ReadAllText(preferencePath).Trim();
            return !string.IsNullOrWhiteSpace(documentPath) && File.Exists(documentPath)
                ? Path.GetFullPath(documentPath)
                : null;
        }
        catch (Exception exception) when (IsExpectedPreferenceFailure(exception))
        {
            return null;
        }
    }

    public static void Save(string preferencesDirectory, string documentPath)
    {
        string? temporaryPath = null;
        try
        {
            var fullPath = Path.GetFullPath(documentPath);
            Directory.CreateDirectory(preferencesDirectory);
            var preferencePath = Path.Combine(preferencesDirectory, FileName);
            temporaryPath = $"{preferencePath}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(temporaryPath, fullPath, new System.Text.UTF8Encoding(false));
            File.Move(temporaryPath, preferencePath, overwrite: true);
        }
        catch (Exception exception) when (IsExpectedPreferenceFailure(exception))
        {
        }
        finally
        {
            DeleteTemporaryPreferenceIfPresent(temporaryPath);
        }
    }

    private static bool IsExpectedPreferenceFailure(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private static void DeleteTemporaryPreferenceIfPresent(string? temporaryPath)
    {
        if (temporaryPath is null || !File.Exists(temporaryPath)) return;

        try { File.Delete(temporaryPath); }
        catch (Exception exception) when (IsExpectedPreferenceFailure(exception)) { }
    }
}
