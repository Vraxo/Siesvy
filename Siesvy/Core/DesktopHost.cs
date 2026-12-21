using System.ComponentModel;
using Photino.NET;
using Siesvy.Documents;
using Siesvy.RecentFiles;

namespace Siesvy.Core;

internal sealed class DesktopHost(string preferencesDirectory, string? initialPath)
{
    private PhotinoWindow? _window;
    private Action? _closeRequestHandler;
    private int _hasUnsavedWork;
    private int _allowClose;

    public string? InitialPath { get; } = initialPath;

    public void Attach(PhotinoWindow window) => _window = window;

    public void RegisterCloseRequestHandler(Action handler) => _closeRequestHandler = handler;

    public void SetHasUnsavedWork(bool hasUnsavedWork) =>
        Interlocked.Exchange(ref _hasUnsavedWork, hasUnsavedWork ? 1 : 0);

    public void HandleWindowClosing(object? sender, CancelEventArgs args)
    {
        if (Volatile.Read(ref _allowClose) != 0 || Volatile.Read(ref _hasUnsavedWork) == 0) return;
        _closeRequestHandler?.Invoke();
        args.Cancel = true;
    }

    public void CloseApplication()
    {
        Interlocked.Exchange(ref _allowClose, 1);
        Window.Close();
    }

    public void SetTitle(string documentName) => Window.SetTitle($"{documentName} · Siesvy");

    public async Task<LoadedDocument?> OpenAsync(string? path = null, CancellationToken cancellationToken = default)
    {
        var selectedPath = path;
        if (string.IsNullOrWhiteSpace(selectedPath))
        {
            var paths = await Window.ShowOpenFileAsync("Open a CSV file", multiSelect: false,
                filters: [("CSV files", ["csv"]), ("All files", ["*"]) ]);
            selectedPath = paths.FirstOrDefault();
        }
        if (string.IsNullOrWhiteSpace(selectedPath)) return null;

        var fullPath = Path.GetFullPath(selectedPath);
        var (csv, settings) = await CsvDocumentStore.LoadAsync(fullPath, cancellationToken);
        LastOpenedDocumentStore.Save(preferencesDirectory, fullPath);
        Window.SetTitle($"{Path.GetFileName(fullPath)} · Siesvy");
        return new LoadedDocument(fullPath, Path.GetFileName(fullPath), csv, settings);
    }

    public async Task<string?> SaveAsync(
        string? path,
        string name,
        string csv,
        DocumentSidecar settings,
        bool saveAs,
        CancellationToken cancellationToken = default)
    {
        var targetPath = saveAs ? null : path;
        if (string.IsNullOrWhiteSpace(targetPath))
        {
            targetPath = await Window.ShowSaveFileAsync("Save CSV",
                filters: [("CSV files", ["csv"])],
                defaultFileName: string.IsNullOrWhiteSpace(name) ? "untitled.csv" : name);
        }
        if (string.IsNullOrWhiteSpace(targetPath)) return null;

        var fullPath = Path.GetFullPath(targetPath);
        await CsvDocumentStore.SaveAsync(fullPath, csv, settings, cancellationToken);
        LastOpenedDocumentStore.Save(preferencesDirectory, fullPath);
        Window.SetTitle($"{Path.GetFileName(fullPath)} · Siesvy");
        return fullPath;
    }

    public Task SaveSettingsAsync(string path, DocumentSidecar settings, CancellationToken cancellationToken = default) =>
        CsvDocumentStore.SaveSettingsAsync(path, settings, cancellationToken);

    public int RegisterCsvAssociation() => CsvAssociation.Register();

    private PhotinoWindow Window => _window ?? throw new InvalidOperationException("The native window is not attached yet.");
}
