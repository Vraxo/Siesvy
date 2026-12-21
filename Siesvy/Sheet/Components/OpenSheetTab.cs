using Siesvy.Documents;
using Siesvy.Sheet;

namespace Siesvy.Sheet.Components;

public sealed class OpenSheetTab
{
    internal Guid Id { get; init; } = Guid.NewGuid();
    internal string DocumentName { get; set; } = "Untitled.csv";
    internal string? DocumentPath { get; set; }
    internal CsvTable Table { get; set; } = new(["Column 1"]);
    internal DocumentSidecar Settings { get; set; } = DocumentSidecar.Default;
    internal bool Dirty { get; set; }
    internal int? SortColumnIndex { get; set; }
    internal string SortDirection { get; set; } = "asc";
    internal int? SelectedRow { get; set; }
    internal int? SelectedColumn { get; set; }
    internal Dictionary<int, int> ColumnWidths { get; set; } = [];
    internal List<SheetHistoryEntry> UndoHistory { get; set; } = [];
    internal List<SheetHistoryEntry> RedoHistory { get; set; } = [];
}
