using Siesvy;

namespace Siesvy.Components;

internal sealed record SheetSnapshot(
    CsvTable Table,
    DocumentSidecar Settings,
    Dictionary<int, int> ColumnWidths,
    int? SortColumnIndex,
    string SortDirection,
    int? SelectedRow,
    int? SelectedColumn);
