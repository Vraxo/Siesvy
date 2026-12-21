using System.Text.Json;
using System.Text.Json.Serialization;

namespace Siesvy;

/// <summary>Per-document presentation settings persisted beside a CSV as &lt;file&gt;.siesvy.json.</summary>
public sealed record DocumentSidecar
{
    public int? LayoutVersion { get; init; }
    public string Theme { get; init; } = "monokai-pro";
    public List<int> HiddenColumns { get; init; } = [];
    public Dictionary<int, int> ColumnWidths { get; init; } = [];
    public bool WrapText { get; init; }
    public bool AutoWidth { get; init; } = true;
    public bool AutoHeight { get; init; } = true;
    public bool ShowRowNumbers { get; init; } = true;
    public int RowHeight { get; init; } = 24;

    public static DocumentSidecar Default => new() { LayoutVersion = 2 };
}

public static class CsvDocumentStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip
    };

    public static string GetSidecarPath(string csvPath) => $"{Path.GetFullPath(csvPath)}.siesvy.json";

    public static async Task<(string Csv, DocumentSidecar Settings)> LoadAsync(
        string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var csv = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        var sidecarPath = GetSidecarPath(path);
        if (!File.Exists(sidecarPath)) return (csv, DocumentSidecar.Default);

        await using var stream = File.OpenRead(sidecarPath);
        var settings = await JsonSerializer.DeserializeAsync<DocumentSidecar>(stream, JsonOptions, cancellationToken)
            .ConfigureAwait(false);
        return (csv, Sanitize(settings ?? DocumentSidecar.Default, migrateLegacyLayout: true));
    }

    public static async Task SaveAsync(
        string path,
        string csv,
        DocumentSidecar settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(csv);
        ArgumentNullException.ThrowIfNull(settings);
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath)!;
        Directory.CreateDirectory(directory);
        await WriteAtomicallyAsync(fullPath, csv, cancellationToken).ConfigureAwait(false);
        var sidecarPath = GetSidecarPath(fullPath);
        await WriteAtomicallyAsync(sidecarPath, JsonSerializer.Serialize(Sanitize(settings), JsonOptions), cancellationToken)
            .ConfigureAwait(false);
    }

    public static async Task SaveSettingsAsync(
        string path, DocumentSidecar settings, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var sidecarPath = GetSidecarPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(sidecarPath)!);
        await WriteAtomicallyAsync(sidecarPath, JsonSerializer.Serialize(Sanitize(settings), JsonOptions), cancellationToken)
            .ConfigureAwait(false);
    }

    private static DocumentSidecar Sanitize(DocumentSidecar settings, bool migrateLegacyLayout = false)
    {
        var isLegacyLayout = migrateLegacyLayout && (settings.LayoutVersion is null or < 2);
        return settings with
        {
            LayoutVersion = 2,
            Theme = string.IsNullOrWhiteSpace(settings.Theme) ? DocumentSidecar.Default.Theme : settings.Theme,
            HiddenColumns = (settings.HiddenColumns ?? []).Where(index => index >= 0).Distinct().ToList(),
            ColumnWidths = (settings.ColumnWidths ?? []).Where(pair => pair.Key >= 0)
                .ToDictionary(pair => pair.Key, pair => Math.Clamp(pair.Value, 90, 1000)),
            AutoHeight = isLegacyLayout || settings.AutoHeight,
            RowHeight = Math.Clamp(isLegacyLayout && settings.RowHeight == 36 ? 24 : settings.RowHeight, 24, 120)
        };
    }

    private static async Task WriteAtomicallyAsync(string path, string content, CancellationToken cancellationToken)
    {
        var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllTextAsync(temporaryPath, content, new System.Text.UTF8Encoding(false), cancellationToken)
                .ConfigureAwait(false);
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }
}
