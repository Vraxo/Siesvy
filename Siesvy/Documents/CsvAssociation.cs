using Microsoft.Win32;

namespace Siesvy.Documents;

internal static class CsvAssociation
{
    private const string ProgramId = "Siesvy.Csv";

    public static int Register()
    {
        if (!OperatingSystem.IsWindows()) return 1;
        var executable = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable)) return 1;
        var command = $"\"{executable}\" \"%1\"";
        using var classes = Registry.CurrentUser.CreateSubKey("Software\\Classes", writable: true);
        using var extension = classes?.CreateSubKey(".csv", writable: true);
        using var progId = classes?.CreateSubKey(ProgramId, writable: true);
        progId?.SetValue(null, "Siesvy CSV document");
        using var icon = progId?.CreateSubKey("DefaultIcon", writable: true);
        icon?.SetValue(null, $"\"{executable}\",0");
        using var openCommand = progId?.CreateSubKey("shell\\open\\command", writable: true);
        openCommand?.SetValue(null, command);
        using var openWith = extension?.CreateSubKey("OpenWithProgids", writable: true);
        openWith?.SetValue(ProgramId, string.Empty);
        return openCommand is null ? 1 : 0;
    }

    public static int Unregister()
    {
        if (!OperatingSystem.IsWindows()) return 1;
        Registry.CurrentUser.DeleteSubKeyTree($"Software\\Classes\\{ProgramId}", throwOnMissingSubKey: false);
        using var extension = Registry.CurrentUser.OpenSubKey("Software\\Classes\\.csv", writable: true);
        using var openWith = extension?.OpenSubKey("OpenWithProgids", writable: true);
        openWith?.DeleteValue(ProgramId, throwOnMissingValue: false);
        return 0;
    }
}
