using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;
using Photino.Blazor;
using Photino.NET;
using Siesvy.Components;

namespace Siesvy;

internal static class Program
{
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

        var preferencesDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Siesvy");
        var initialPath = args.FirstOrDefault(argument => !argument.StartsWith("-", StringComparison.Ordinal));
        if (string.IsNullOrWhiteSpace(initialPath))
            initialPath = LastOpenedDocumentStore.Load(preferencesDirectory);

        var webRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        var hostPagePath = Path.Combine(webRoot, "index.html");
        var appCssPath = Path.Combine(webRoot, "app.css");
        AppDiagnostics.Write($"Starting Razor host; index.html exists: {File.Exists(hostPagePath)}; app.css exists: {File.Exists(appCssPath)}.");
        var builder = PhotinoBlazorApp.CreateBuilder(args);
        builder.Services.AddSingleton(new DesktopHost(preferencesDirectory, initialPath));
        builder.RootComponents.Add<SiesvyApp>("app");
        builder.ConfigureBlazor(options =>
        {
            options.AppBaseUri = new Uri("app://localhost/");
            options.HostPage = "index.html";
        });
        builder.ConfigureMainWindow(window =>
        {
            window
                .SetTitle("Siesvy · CSV Studio")
                .SetSize(1500, 960)
                .SetDevToolsEnabled(true)
                .SetBrowserAcceleratorKeysEnabled(true);
            if (OperatingSystem.IsWindows())
            {
                var profilePath = Path.Combine(preferencesDirectory, "WebView2");
                Directory.CreateDirectory(profilePath);
                window.SetUserDataFolder(profilePath);
                AppDiagnostics.Write($"WebView2 runtime available: {PhotinoApplication.IsWebView2RuntimeAvailable()}; using app-specific profile at {profilePath}.");
            }
        });

        using var app = builder.Build();
        var window = app.MainWindow;
        app.Services.GetRequiredService<DesktopHost>().Attach(window);
        AppDiagnostics.Write("PhotinoX Blazor application built; native window created.");
        window.RegisterNavigationStartingHandler((_, eventArgs) =>
            AppDiagnostics.Write($"WebView navigation starting: {eventArgs.Uri}"));
        window.RegisterContentLoadingHandler((_, eventArgs) =>
            AppDiagnostics.Write($"WebView content loading: {eventArgs.Uri}"));
        window.RegisterInitialContentLoadedHandler((_, eventArgs) =>
            AppDiagnostics.Write($"WebView initial content loaded: {eventArgs.Uri}"));
        window.RegisterWebViewAttachFailedHandler((_, eventArgs) =>
            AppDiagnostics.Write($"WebView attach failed: HRESULT 0x{eventArgs.ErrorCode:X8} ({Marshal.GetExceptionForHR(eventArgs.ErrorCode)?.Message ?? "unknown error"})."));
        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
            AppDiagnostics.Write("Unhandled application exception.", eventArgs.ExceptionObject as Exception);

        return app.Run();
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
            catch { }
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
