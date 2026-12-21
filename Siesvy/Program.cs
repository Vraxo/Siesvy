using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using Photino.NET;

namespace Siesvy;

internal static class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static DocumentSidecar ReadSettings(JsonElement root) =>
        root.TryGetProperty("settings", out var settings)
            ? JsonSerializer.Deserialize<DocumentSidecar>(settings.GetRawText(), JsonOptions) ?? DocumentSidecar.Default
            : DocumentSidecar.Default;

    [STAThread]
    private static int Main(string[] args)
    {
        try { return Run(args); }
        catch (Exception exception)
        {
            AppDiagnostics.Write("Fatal application startup error.", exception);
            return 1;
        }
    }

    private static int Run(string[] args)
    {
        AppDiagnostics.Write("Starting Siesvy.");
        if (args.Contains("--register-csv", StringComparer.OrdinalIgnoreCase))
            return CsvAssociation.Register();
        if (args.Contains("--unregister-csv", StringComparer.OrdinalIgnoreCase))
            return CsvAssociation.Unregister();

        var initialPath = args.FirstOrDefault(argument => !argument.StartsWith("-", StringComparison.Ordinal));
        var preferencesDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Siesvy");
        if (string.IsNullOrWhiteSpace(initialPath))
            initialPath = LastOpenedDocumentStore.Load(preferencesDirectory);

        var indexPath = Path.Combine(AppContext.BaseDirectory, "wwwroot", "index.html");
        var wwwroot = Path.GetDirectoryName(indexPath)!;
        AppDiagnostics.Write($"Initializing desktop window; UI file exists: {File.Exists(indexPath)}; app.js exists: {File.Exists(Path.Combine(wwwroot, "app.js"))}; styles.css exists: {File.Exists(Path.Combine(wwwroot, "styles.css"))}.");
        var application = new PhotinoApplication { ShutdownMode = PhotinoShutdownMode.OnMainWindowClose };
        var window = new PhotinoWindow()
            .SetTitle("Siesvy · CSV Studio")
            .SetSize(1500, 960)
            .Center()
            .SetDevToolsEnabled(true)
            .SetBrowserAcceleratorKeysEnabled(true);
        if (OperatingSystem.IsWindows())
        {
            var webViewDataPath = Path.Combine(preferencesDirectory, "WebView2");
            Directory.CreateDirectory(webViewDataPath);
            AppDiagnostics.Write($"WebView2 runtime available: {PhotinoApplication.IsWebView2RuntimeAvailable()}; using app-specific profile at {webViewDataPath}.");
            window.SetUserDataFolder(webViewDataPath);
        }
        window.Load(indexPath);
        AppDiagnostics.Write("Desktop window created and UI load requested.");
        window.RegisterNavigationStartingHandler((_, eventArgs) =>
            AppDiagnostics.Write($"WebView navigation starting: {eventArgs.Uri}"));
        window.RegisterContentLoadingHandler((_, eventArgs) =>
            AppDiagnostics.Write($"WebView content loading: {eventArgs.Uri}"));
        window.RegisterInitialContentLoadedHandler((_, eventArgs) =>
            AppDiagnostics.Write($"WebView initial content loaded: {eventArgs.Uri}"));
        window.RegisterWebViewAttachFailedHandler((_, eventArgs) =>
            AppDiagnostics.Write($"WebView attach failed: HRESULT 0x{eventArgs.ErrorCode:X8} ({Marshal.GetExceptionForHR(eventArgs.ErrorCode)?.Message ?? "unknown error"})."));

        window.RegisterWebMessageReceivedHandler(async (_, eventArgs) =>
        {
            try
            {
                using var message = JsonDocument.Parse(eventArgs.Message);
                var root = message.RootElement;
                var action = root.GetProperty("action").GetString();
                switch (action)
                {
                    case "ready":
                        AppDiagnostics.Write("Web UI sent its ready signal.");
                        Send(new { type = "host-ready", path = initialPath });
                        break;
                    case "startup-error":
                        AppDiagnostics.Write($"Web UI startup error: {root.GetProperty("message").GetString()}");
                        break;
                    case "open":
                    {
                        var paths = window.ShowOpenFile("Open a CSV file", multiSelect: false,
                            filters: [("CSV files", ["csv"]), ("All files", ["*"])]);
                        if (paths.Length > 0) await LoadFileAsync(paths[0]);
                        break;
                    }
                    case "load-path":
                        await LoadFileAsync(root.GetProperty("path").GetString()!);
                        break;
                    case "save":
                    case "save-as":
                    {
                        var path = action == "save-as" ? null : root.TryGetProperty("path", out var pathNode)
                            ? pathNode.GetString() : null;
                        if (string.IsNullOrWhiteSpace(path))
                        {
                            var suggested = root.TryGetProperty("name", out var nameNode)
                                ? nameNode.GetString() : "untitled.csv";
                            path = window.ShowSaveFile("Save CSV", filters: [("CSV files", ["csv"])], defaultFileName: suggested);
                        }
                        if (!string.IsNullOrWhiteSpace(path))
                        {
                            var csv = root.GetProperty("csv").GetString() ?? string.Empty;
                            var settings = ReadSettings(root);
                            await CsvDocumentStore.SaveAsync(path, csv, settings);
                            LastOpenedDocumentStore.Save(preferencesDirectory, path);
                            window.SetTitle($"{Path.GetFileName(path)} · Siesvy");
                            Send(new { type = "saved", path, sidecar = CsvDocumentStore.GetSidecarPath(path) });
                        }
                        break;
                    }
                    case "save-settings":
                    {
                        var path = root.GetProperty("path").GetString();
                        if (!string.IsNullOrWhiteSpace(path))
                        {
                            await CsvDocumentStore.SaveSettingsAsync(path, ReadSettings(root));
                            Send(new { type = "settings-saved" });
                        }
                        break;
                    }
                    case "register-association":
                        Send(new { type = "association-result", success = CsvAssociation.Register() == 0 });
                        break;
                }
            }
            catch (Exception exception)
            {
                AppDiagnostics.Write("Desktop host message failed.", exception);
                Send(new { type = "host-error", message = exception.Message });
            }
        });

        void Send(object payload) => window.SendWebMessage(JsonSerializer.Serialize(payload, JsonOptions));

        async Task LoadFileAsync(string path)
        {
            var fullPath = Path.GetFullPath(path);
            var (csv, settings) = await CsvDocumentStore.LoadAsync(fullPath);
            LastOpenedDocumentStore.Save(preferencesDirectory, fullPath);
            Send(new { type = "loaded", path = fullPath, csv, settings });
            window.SetTitle($"{Path.GetFileName(fullPath)} · Siesvy");
        }

        return application.Run(window);
    }
}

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
            catch
            {
                // Diagnostics must never prevent the application from starting.
            }
        }
    }

    private static void Append(string path, string entry)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        lock (Gate) File.AppendAllText(path, entry);
    }
}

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
