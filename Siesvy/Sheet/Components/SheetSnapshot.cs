using Siesvy.Documents;
using Siesvy.Sheet;

namespace Siesvy.Sheet.Components;

internal sealed record SheetSnapshot(
    CsvTable Table,
    DocumentSidecar Settings,
    Dictionary<int, int> ColumnWidths,
    int? SortColumnIndex,
    string SortDirection,
    int? SelectedRow,
    int? SelectedColumn);
