namespace Siesvy.Documents;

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
