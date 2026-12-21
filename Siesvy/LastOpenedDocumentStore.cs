namespace Siesvy;

/// <summary>Stores the user's last successfully opened CSV outside the document sidecar.</summary>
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
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (NotSupportedException)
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
        catch (IOException)
        {
            // Remembering the last file is optional and must not interrupt editing or saving.
        }
        catch (UnauthorizedAccessException)
        {
            // The app can continue when its per-user preference folder is unavailable.
        }
        catch (ArgumentException)
        {
            // Ignore invalid paths for this optional preference.
        }
        catch (NotSupportedException)
        {
            // Ignore unsupported paths for this optional preference.
        }
        finally
        {
            if (temporaryPath is not null && File.Exists(temporaryPath))
            {
                try { File.Delete(temporaryPath); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
