using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using Siesvy.Core;
using Siesvy.Documents;
using Siesvy.Sheet;

namespace Siesvy.Sheet.Components;

public partial class SiesvyApp : ComponentBase, IAsyncDisposable
{
    private static readonly string StarterCsv = string.Join('\n',
    [
        "Order,Customer,Email,Status,Total,Placed on",
        "SV-1048,Maya Chen,maya.chen@example.com,Paid,248.00,2026-03-18",
        "SV-1049,Oliver Park,oliver.park@example.com,Processing,96.50,2026-03-18",
        "SV-1050,Sam Rivera,sam.rivera@example.com,Paid,\"1,420.00\",2026-03-17",
        "SV-1051,Noor Patel,noor.patel@example.com,Shipped,318.75,2026-03-17",
        "SV-1052,Jamie Brooks,jamie.brooks@example.com,Refunded,64.00,2026-03-16",
        "SV-1053,Alex Morgan,alex.morgan@example.com,Paid,512.00,2026-03-16",
        "SV-1054,Robin Lee,robin.lee@example.com,Processing,179.25,2026-03-15",
        "SV-1055,Casey Nguyen,casey.nguyen@example.com,Paid,88.00,2026-03-15"
    ]);

    private static readonly string[] SupportedThemes = ["monokai-pro", "monokai-spectrum", "twilight", "paper"];
    private static readonly string[] ColumnPalette = ["#ff6188", "#fc9867", "#ffd866", "#a9dc76", "#78dce8", "#ab9df2"];

    [Inject] private DesktopHost Host { get; set; } = default!;
    [Inject] private IJSRuntime JavaScript { get; set; } = default!;

    private CsvTable Table { get; set; } = new(["Column 1"]);
    private DocumentSidecar Settings { get; set; } = DocumentSidecar.Default;
    private string DocumentName { get; set; } = "Untitled.csv";
    private string? DocumentPath { get; set; }
    private bool Dirty { get; set; }
    private string SearchQuery { get; set; } = string.Empty;
    private string SourceText { get; set; } = string.Empty;
    private string SourceError { get; set; } = string.Empty;
    private string ToastMessage { get; set; } = string.Empty;
    private string ToastKind { get; set; } = string.Empty;
    private string Popover { get; set; } = string.Empty;
    private string PopoverPosition { get; set; } = string.Empty;
    private bool SettingsOpen { get; set; }
    private bool SourceOpen { get; set; }
    private bool ShortcutsOpen { get; set; }
    private bool SearchOpen { get; set; }
    private bool CloseConfirmationOpen { get; set; }
    private bool _focusSearchOnRender;
    private bool _isSavingAll;
    private int UnsavedDocumentCount => OpenTabs.Count(tab => tab.Id == ActiveTabId ? Dirty : tab.Dirty);
    private List<OpenSheetTab> OpenTabs { get; } = [];
    private Guid ActiveTabId { get; set; }
    private int? SelectedRow { get; set; }
    private int? SelectedColumn { get; set; }
    private int EditingColumnIndex { get; set; } = -1;
    private string EditingColumnName { get; set; } = string.Empty;
    private int ContextRow { get; set; }
    private int ContextColumn { get; set; }
    private int _csvByteCount;
    private int _visibleRowCount;
    private List<int> _visibleRowIndices = [];
    private List<int> _visibleRows = [];
    private Dictionary<int, int> _columnWidths = [];
    private Dictionary<int, int> _autoFitWidths = [];
    private Dictionary<int, int> _autoFitLongestLengths = [];
    private List<(string Label, string Name)> _columnTypes = [];
    private readonly List<SheetHistoryEntry> _undoHistory = [];
    private readonly List<SheetHistoryEntry> _redoHistory = [];
    private IJSObjectReference? _resizeModule;
    private DotNetObjectReference<SiesvyApp>? _selfReference;
    private CancellationTokenSource? _toastCancellation;
    private readonly Dictionary<string, (CancellationTokenSource Cancellation, DocumentSidecar Settings, Task SaveTask)> _settingsCancellations = new(StringComparer.OrdinalIgnoreCase);

    private IReadOnlyList<int> VisibleColumnIndices =>
        Enumerable.Range(0, Table.ColumnCount).Where(index => !Settings.HiddenColumns.Contains(index)).ToArray();

    private List<int> VisibleRows => _visibleRows;

    private int EffectiveRowHeight => Math.Clamp(Settings.RowHeight, 24, 120);
    private string AppStyle => $"--row-height:{EffectiveRowHeight}px;";
    private int CsvByteCount => _csvByteCount;
    private string TableStyle => $"width:{TableWidth};";
    private string SaveStatus => Dirty ? "Unsaved changes" : DocumentPath is null ? "Ready to save" : "Saved to file";
    private string SelectionSummary => SelectedRow is int row && SelectedColumn is int column && column < Table.ColumnCount
        ? $"{Table.Columns[column]} · row {row + 1}"
        : "Select a cell to get started";
    private string DatasetSummary
    {
        get
        {
            var rows = SearchQuery.Trim().Length > 0
                ? $"Showing {_visibleRowCount} of {Table.RowCount} rows"
                : $"{Table.RowCount} {(Table.RowCount == 1 ? "row" : "rows")}";
            var visibleColumns = VisibleColumnIndices.Count;
            var columns = visibleColumns == Table.ColumnCount
                ? $"{Table.ColumnCount} {(Table.ColumnCount == 1 ? "column" : "columns")}"
                : $"{visibleColumns} of {Table.ColumnCount} columns";
            return $"{rows} · {columns}";
        }
    }

    private string TableWidth
    {
        get
        {
            var columns = VisibleColumnIndices;
            if (!Settings.AutoWidth && _columnWidths.Count == 0) return "100%";
            var total = (Settings.AutoWidth
                ? columns.Sum(ColumnWidth)
                : columns.Sum(index => _columnWidths.GetValueOrDefault(index)))
                + (Settings.ShowRowNumbers ? 45 : 0) + 38;
            return $"max(100%, {total}px)";
        }
    }

    protected override async Task OnInitializedAsync()
    {
        if (!string.IsNullOrWhiteSpace(Host.InitialPath))
        {
            try
            {
                var document = await Host.OpenAsync(Host.InitialPath);
                if (document is not null) await LoadDocumentAsync(document);
                else LoadStarterSheet();
            }
            catch (Exception exception)
            {
                AppDiagnostics.Write("Could not load the initial CSV document.", exception);
                LoadStarterSheet();
                ShowToast($"Could not open the requested CSV: {exception.Message}", "error");
            }
        }
        else LoadStarterSheet();

        RefreshDerivedData();
        ActiveTabId = Guid.NewGuid();
        OpenTabs.Add(CaptureActiveTab(ActiveTabId));
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            Host.RegisterCloseRequestHandler(RequestCloseConfirmation);
            try
            {
                _resizeModule = await JavaScript.InvokeAsync<IJSObjectReference>("import", "./columnResize.js");
                _selfReference = DotNetObjectReference.Create(this);
                await _resizeModule.InvokeVoidAsync("bind", "siesvy-root", _selfReference);
            }
            catch (Exception exception)
            {
                AppDiagnostics.Write("Could not initialize column resizing and keyboard shortcuts.", exception);
            }
        }

        Host.SetHasUnsavedWork(UnsavedDocumentCount > 0 || _settingsCancellations.Count > 0);

        if (_focusSearchOnRender && _resizeModule is not null)
        {
            _focusSearchOnRender = false;
            await _resizeModule.InvokeVoidAsync("focusSearch");
        }
    }

    private void RequestCloseConfirmation()
    {
        _ = InvokeAsync(() =>
        {
            CloseConfirmationOpen = true;
            StateHasChanged();
        });
    }

    private void LoadStarterSheet()
    {
        Table = CsvTable.Parse(StarterCsv);
        Settings = DocumentSidecar.Default;
        DocumentName = "quarterly-orders.csv";
        DocumentPath = null;
        Dirty = false;
        _columnWidths.Clear();
        _undoHistory.Clear();
        _redoHistory.Clear();
    }

    private async Task LoadDocumentAsync(LoadedDocument document)
    {
        Table = await Task.Run(() => CsvTable.Parse(document.Csv));
        Settings = SanitizeSettings(document.Settings);
        _columnWidths = Settings.ColumnWidths.ToDictionary(pair => pair.Key, pair => pair.Value);
        DocumentName = document.Name;
        DocumentPath = document.Path;
        Dirty = false;
        SearchOpen = false;
        SearchQuery = string.Empty;
        SelectedRow = null;
        SelectedColumn = null;
        _undoHistory.Clear();
        _redoHistory.Clear();
        SortColumnIndex = null;
        Popover = string.Empty;
        RefreshDerivedData();
    }

    private OpenSheetTab CaptureActiveTab(Guid id) => new()
    {
        Id = id,
        DocumentName = DocumentName,
        DocumentPath = DocumentPath,
        Table = Table.Clone(),
        Settings = Settings,
        Dirty = Dirty,
        SortColumnIndex = SortColumnIndex,
        SortDirection = SortDirection,
        SelectedRow = SelectedRow,
        SelectedColumn = SelectedColumn,
        ColumnWidths = _columnWidths.ToDictionary(pair => pair.Key, pair => pair.Value),
        UndoHistory = _undoHistory.ToList(),
        RedoHistory = _redoHistory.ToList()
    };

    private void StoreActiveTab()
    {
        var index = OpenTabs.FindIndex(tab => tab.Id == ActiveTabId);
        if (index >= 0) OpenTabs[index] = CaptureActiveTab(ActiveTabId);
    }

    private void SwitchTab(Guid id)
    {
        if (id == ActiveTabId) return;
        var tab = OpenTabs.FirstOrDefault(openTab => openTab.Id == id);
        if (tab is null) return;
        StoreActiveTab();
        ActivateTab(tab);
    }

    private void ActivateTab(OpenSheetTab tab)
    {
        ActiveTabId = tab.Id;
        Table = tab.Table.Clone();
        Settings = tab.Settings;
        DocumentName = tab.DocumentName;
        DocumentPath = tab.DocumentPath;
        Dirty = tab.Dirty;
        SortColumnIndex = tab.SortColumnIndex;
        SortDirection = tab.SortDirection;
        SelectedRow = tab.SelectedRow;
        SelectedColumn = tab.SelectedColumn;
        _columnWidths = tab.ColumnWidths.ToDictionary(pair => pair.Key, pair => pair.Value);
        _undoHistory.Clear();
        _undoHistory.AddRange(tab.UndoHistory);
        _redoHistory.Clear();
        _redoHistory.AddRange(tab.RedoHistory);
        SearchOpen = false;
        SearchQuery = string.Empty;
        Popover = string.Empty;
        EditingColumnIndex = -1;
        SourceOpen = false;
        SettingsOpen = false;
        ShortcutsOpen = false;
        RefreshDerivedData();
        Host.SetTitle(DocumentName);
    }

    private static DocumentSidecar SanitizeSettings(DocumentSidecar settings) => settings with
    {
        Theme = SupportedThemes.Contains(settings.Theme, StringComparer.Ordinal) ? settings.Theme : "monokai-pro",
        HiddenColumns = settings.HiddenColumns.Where(index => index >= 0).Distinct().ToList(),
        ColumnWidths = settings.ColumnWidths.Where(pair => pair.Key >= 0).ToDictionary(pair => pair.Key, pair => Math.Clamp(pair.Value, 90, 1000)),
        RowHeight = Math.Clamp(settings.RowHeight, 24, 120)
    };

    private void RefreshDerivedData(bool recalculateAutoWidths = true, bool recalculateColumnTypes = true, bool recalculateCsvByteCount = true, bool rebuildVisibleRows = true)
    {
        _columnWidths = _columnWidths.Where(pair => pair.Key < Table.ColumnCount)
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        Settings = Settings with
        {
            HiddenColumns = Settings.HiddenColumns.Where(index => index < Table.ColumnCount).Distinct().ToList(),
            ColumnWidths = _columnWidths.Where(pair => pair.Key < Table.ColumnCount).ToDictionary(pair => pair.Key, pair => pair.Value)
        };
        if (rebuildVisibleRows) RebuildVisibleRows();
        if (recalculateAutoWidths) RecalculateAutoWidths();
        if (recalculateColumnTypes) RecalculateColumnTypes();
        if (recalculateCsvByteCount) _csvByteCount = Encoding.UTF8.GetByteCount(Table.ToCsv());
    }

    private void RebuildVisibleRows()
    {
        var query = SearchQuery.Trim();
        IEnumerable<int> indices = Enumerable.Range(0, Table.RowCount);
        if (query.Length > 0)
        {
            indices = indices.Where(rowIndex => Table.Rows[rowIndex].Any(value =>
                value.Contains(query, StringComparison.CurrentCultureIgnoreCase)));
        }
        if (SortColumnIndex is int sortColumn)
        {
            indices = SortDirection == "asc"
                ? indices.OrderBy(index => Table.GetCell(index, sortColumn), Comparer<string>.Create(CompareCellValues))
                : indices.OrderByDescending(index => Table.GetCell(index, sortColumn), Comparer<string>.Create(CompareCellValues));
        }
        _visibleRowIndices = indices.ToList();
        _visibleRows = _visibleRowIndices;
        _visibleRowCount = _visibleRowIndices.Count;
    }

    private static int CompareCellValues(string left, string right)
    {
        if (decimal.TryParse(left, NumberStyles.Currency | NumberStyles.Number, CultureInfo.InvariantCulture, out var leftNumber)
            && decimal.TryParse(right, NumberStyles.Currency | NumberStyles.Number, CultureInfo.InvariantCulture, out var rightNumber))
            return leftNumber.CompareTo(rightNumber);
        return StringComparer.CurrentCultureIgnoreCase.Compare(left, right);
    }

    private int ColumnWidth(int index) =>
        _columnWidths.TryGetValue(index, out var width) ? width : AutoFitColumnWidth(index);

    private int AutoFitColumnWidth(int index) =>
        _autoFitWidths.TryGetValue(index, out var width) ? width : 130;

    private void RecalculateAutoWidths()
    {
        var longestLengths = Enumerable.Range(0, Table.ColumnCount)
            .Select(column => Table.Columns[column].Length).ToArray();
        foreach (var row in Table.Rows)
        {
            for (var column = 0; column < Table.ColumnCount; column++)
                longestLengths[column] = Math.Max(longestLengths[column], row[column].Length);
        }
        _autoFitLongestLengths = Enumerable.Range(0, Table.ColumnCount)
            .ToDictionary(column => column, column => longestLengths[column]);
        _autoFitWidths = longestLengths.Select((length, column) => (column, width: AutoFitWidth(length)))
            .ToDictionary(item => item.column, item => item.width);
    }

    private static int AutoFitWidth(int longest) =>
        Math.Clamp((int)Math.Ceiling(longest * 7.2 + 82), 130, 520);

    private string ColumnStyle(int index) => Settings.AutoWidth || _columnWidths.ContainsKey(index) ? $"width:{ColumnWidth(index)}px" : "width:auto";

    private string ColumnColor(int index) => ColumnPalette[index % ColumnPalette.Length];

    private string SortGlyph(int index) => SortColumnIndex == index ? SortDirection == "asc" ? " ↑" : " ↓" : string.Empty;

    private string HeaderTooltip(int index, (string Label, string Name) type) =>
        $"{Table.Columns[index]} · {type.Name}. Click to sort; double-click the name to rename; right-click for column actions. Drag the right edge to resize; double-click it to autofit.";

    private static bool IsNumericValue(string value)
    {
        var normalized = value.Trim();
        if (normalized.EndsWith('%')) normalized = normalized[..^1].TrimEnd();
        normalized = normalized.TrimStart('$', '€', '£', '¥').TrimStart();
        return decimal.TryParse(normalized, NumberStyles.Currency | NumberStyles.Number, CultureInfo.InvariantCulture, out _);
    }

    private (string Label, string Name) GetColumnType(int index) =>
        index < _columnTypes.Count ? _columnTypes[index] : CalculateColumnType(index);

    private void RecalculateColumnTypes()
    {
        _columnTypes = Enumerable.Range(0, Table.ColumnCount).Select(CalculateColumnType).ToList();
    }

    private (string Label, string Name) CalculateColumnType(int index)
    {
        var values = Table.Rows.Take(500).Select(row => row[index].Trim()).Where(value => value.Length > 0).ToArray();
        if (values.Length == 0) return ("ABC", "Text");
        if (values.All(value => value.Equals("true", StringComparison.OrdinalIgnoreCase)
            || value.Equals("false", StringComparison.OrdinalIgnoreCase)
            || value.Equals("yes", StringComparison.OrdinalIgnoreCase)
            || value.Equals("no", StringComparison.OrdinalIgnoreCase))) return ("T/F", "Boolean");
        if (values.All(IsNumericValue)) return ("123", "Number");
        if (values.All(value => DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
            || DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out _))) return ("DATE", "Date");
        return ("ABC", "Text");
    }

    private static bool IsChecked(ChangeEventArgs args) => args.Value is bool value && value;

    private int? SortColumnIndex { get; set; }
    private string SortDirection { get; set; } = "asc";

    private void SelectCell(int row, int column)
    {
        if (SelectedRow == row && SelectedColumn == column) return;
        SelectedRow = row;
        SelectedColumn = column;
    }

    private void ChangeCell(int row, int column, string? value)
    {
        var next = value ?? string.Empty;
        var previous = Table.GetCell(row, column);
        if (previous == next) return;
        PushCellHistory(row, column, previous, next);
        ApplyCellChange(row, column, next);
    }

    private void ApplyCellChange(int row, int column, string next)
    {
        var previous = Table.GetCell(row, column);
        var query = SearchQuery.Trim();
        var rowMatchedBefore = query.Length > 0 && Table.Rows[row].Any(cell =>
            cell.Contains(query, StringComparison.CurrentCultureIgnoreCase));
        Table.SetCell(row, column, next);
        Dirty = true;
        UpdateAutoFitWidth(column, previous, next);
        if (column < _columnTypes.Count && row < 500) _columnTypes[column] = CalculateColumnType(column);
        else if (_columnTypes.Count != Table.ColumnCount) RecalculateColumnTypes();
        _csvByteCount += CsvFieldByteCount(next) - CsvFieldByteCount(previous);
        var rowMatchesAfter = query.Length > 0 && Table.Rows[row].Any(cell =>
            cell.Contains(query, StringComparison.CurrentCultureIgnoreCase));
        var rebuildVisibleRows = SortColumnIndex == column || rowMatchedBefore != rowMatchesAfter;
        RefreshDerivedData(recalculateAutoWidths: false, recalculateColumnTypes: false,
            recalculateCsvByteCount: false, rebuildVisibleRows: rebuildVisibleRows);
    }

    private void UpdateAutoFitWidth(int column, string previous, string next)
    {
        var longest = _autoFitLongestLengths.GetValueOrDefault(column, Table.Columns[column].Length);
        if (next.Length > longest) longest = next.Length;
        else if (previous.Length == longest && next.Length < previous.Length)
        {
            longest = Table.Columns[column].Length;
            foreach (var row in Table.Rows)
                longest = Math.Max(longest, row[column].Length);
        }
        _autoFitLongestLengths[column] = longest;
        _autoFitWidths[column] = AutoFitWidth(longest);
    }

    private static int CsvFieldByteCount(string value)
    {
        var requiresQuotes = value.IndexOfAny([',', '"', '\r', '\n']) >= 0 || value != value.Trim();
        var escapedQuoteBytes = value.Count(character => character == '"');
        return Encoding.UTF8.GetByteCount(value) + escapedQuoteBytes + (requiresQuotes ? 2 : 0);
    }

    private void AddRow()
    {
        PushHistory();
        Table.AddRow();
        SortColumnIndex = null;
        SelectedRow = Table.RowCount - 1;
        SelectedColumn = Table.ColumnCount > 0 ? 0 : null;
        Dirty = true;
        RefreshDerivedData();
        ShowToast("New row added", "success");
    }

    private void AddColumn()
    {
        PushHistory();
        Table.AddColumn();
        Dirty = true;
        RefreshDerivedData();
        ShowToast($"{Table.Columns[^1]} added", "success");
    }

    private void DeleteRow(int index)
    {
        if (index < 0 || index >= Table.RowCount) return;
        PushHistory();
        Table.DeleteRow(index);
        SortColumnIndex = null;
        if (SelectedRow == index) SelectedRow = null;
        else if (SelectedRow is int selectedRow && selectedRow > index) SelectedRow = selectedRow - 1;
        Popover = string.Empty;
        Dirty = true;
        RefreshDerivedData();
        ShowToast("Row deleted");
    }

    private void DeleteColumn(int index)
    {
        if (Table.ColumnCount <= 1) { ShowToast("A sheet needs at least one column", "error"); return; }
        PushHistory();
        Table.DeleteColumn(index);
        Settings = Settings with
        {
            HiddenColumns = Settings.HiddenColumns.Where(hidden => hidden != index).Select(hidden => hidden > index ? hidden - 1 : hidden).ToList()
        };
        _columnWidths = _columnWidths.Where(pair => pair.Key != index)
            .ToDictionary(pair => pair.Key > index ? pair.Key - 1 : pair.Key, pair => pair.Value);
        Settings = Settings with { ColumnWidths = _columnWidths.ToDictionary(pair => pair.Key, pair => pair.Value) };
        if (SelectedColumn == index) SelectedColumn = null;
        else if (SelectedColumn is int selectedColumn && selectedColumn > index) SelectedColumn = selectedColumn - 1;
        if (SortColumnIndex == index) SortColumnIndex = null;
        else if (SortColumnIndex is int sortedColumn && sortedColumn > index) SortColumnIndex = sortedColumn - 1;
        Popover = string.Empty;
        Dirty = true;
        RefreshDerivedData();
    }

    private void MoveColumn(int from, int to)
    {
        if (to < 0 || to >= Table.ColumnCount || from == to) return;
        PushHistory();
        var movedHidden = Settings.HiddenColumns.Contains(from);
        var hidden = Settings.HiddenColumns.Select(index => index == from ? to
            : from < to && index > from && index <= to ? index - 1
            : from > to && index >= to && index < from ? index + 1 : index).ToList();
        if (movedHidden && !hidden.Contains(to)) hidden.Add(to);
        Settings = Settings with { HiddenColumns = hidden };
        _columnWidths = _columnWidths.ToDictionary(pair => pair.Key == from ? to
            : from < to && pair.Key > from && pair.Key <= to ? pair.Key - 1
            : from > to && pair.Key >= to && pair.Key < from ? pair.Key + 1 : pair.Key, pair => pair.Value);
        Settings = Settings with { ColumnWidths = _columnWidths.ToDictionary(pair => pair.Key, pair => pair.Value) };
        Table.MoveColumn(from, to);
        if (SelectedColumn == from) SelectedColumn = to;
        else if (SelectedColumn is int selectedColumn && from < to && selectedColumn > from && selectedColumn <= to) SelectedColumn = selectedColumn - 1;
        else if (SelectedColumn is int selectedColumnBefore && from > to && selectedColumnBefore >= to && selectedColumnBefore < from) SelectedColumn = selectedColumnBefore + 1;
        if (SortColumnIndex == from) SortColumnIndex = to;
        else if (SortColumnIndex is int sortedColumn && from < to && sortedColumn > from && sortedColumn <= to) SortColumnIndex = sortedColumn - 1;
        else if (SortColumnIndex is int sortedColumnBefore && from > to && sortedColumnBefore >= to && sortedColumnBefore < from) SortColumnIndex = sortedColumnBefore + 1;
        Popover = string.Empty;
        Dirty = true;
        RefreshDerivedData();
    }

    private void MoveRow(int from, int to)
    {
        if (to < 0 || to >= Table.RowCount || from == to) return;
        PushHistory();
        Table.MoveRow(from, to);
        SortColumnIndex = null;
        if (SelectedRow == from) SelectedRow = to;
        else if (SelectedRow is int selectedRow && from < to && selectedRow > from && selectedRow <= to) SelectedRow = selectedRow - 1;
        else if (SelectedRow is int selectedRowBefore && from > to && selectedRowBefore >= to && selectedRowBefore < from) SelectedRow = selectedRowBefore + 1;
        Popover = string.Empty;
        Dirty = true;
        RefreshDerivedData();
    }

    private void ToggleColumn(int index)
    {
        var hidden = Settings.HiddenColumns.ToList();
        if (!hidden.Remove(index)) hidden.Add(index);
        UpdateSetting(Settings with { HiddenColumns = hidden });
        Popover = string.Empty;
    }

    private void SortColumn(int index)
    {
        if (SortColumnIndex == index) SortDirection = SortDirection == "asc" ? "desc" : "asc";
        else { SortColumnIndex = index; SortDirection = "asc"; }
        RebuildVisibleRows();
    }

    private void BeginRenameColumn(int index)
    {
        if (index < 0 || index >= Table.ColumnCount) return;
        EditingColumnIndex = index;
        EditingColumnName = Table.Columns[index];
        Popover = string.Empty;
    }

    private void CommitColumnRename()
    {
        if (EditingColumnIndex < 0 || EditingColumnIndex >= Table.ColumnCount) return;
        var name = EditingColumnName.Trim();
        if (name != Table.Columns[EditingColumnIndex])
        {
            PushHistory();
            var columns = Table.Columns.ToList();
            columns[EditingColumnIndex] = name;
            Table = new CsvTable(columns, Table.Rows);
            Dirty = true;
            RefreshDerivedData();
        }
        EditingColumnIndex = -1;
    }

    private async Task HandleRenameKey(KeyboardEventArgs args)
    {
        if (args.Key == "Escape")
        {
            EditingColumnIndex = -1;
            await InvokeAsync(StateHasChanged);
        }
        else if (args.Key == "Enter")
        {
            CommitColumnRename();
        }
    }

    private void ShowRowMenu(MouseEventArgs args, int index)
    {
        ContextRow = index;
        SetPopover("row", args);
    }

    private void ShowColumnMenu(MouseEventArgs args, int index)
    {
        ContextColumn = index;
        SetPopover("column", args);
    }

    private async Task HandleMenuPopover((string Name, MouseEventArgs Args) request)
    {
        if (Popover == request.Name)
        {
            Popover = string.Empty;
            return;
        }

        SetPopover(request.Name, request.Args);
        if (!IsTopLevelMenu(request.Name)) return;

        try
        {
            _resizeModule ??= await JavaScript.InvokeAsync<IJSObjectReference>("import", "./columnResize.js");
            var position = await _resizeModule.InvokeAsync<double[]?>("getMenuPosition", request.Name);
            if (Popover == request.Name && position is { Length: >= 2 })
                PopoverPosition = $"left:{Math.Max(8, position[0])}px;top:{Math.Max(8, position[1])}px";
        }
        catch (JSException exception)
        {
            AppDiagnostics.Write("Could not anchor the menu to its menu bar button.", exception);
        }
    }

    private static bool IsTopLevelMenu(string name) =>
        name is "file" or "edit" or "insert" or "view" or "tools" or "help";

    private void SetPopover(string popover, MouseEventArgs args)
    {
        Popover = popover;
        var menuOffset = popover is "file" or "edit" or "insert" or "view" or "tools" or "help" or "columns" ? 20 : 0;
        PopoverPosition = $"left:{Math.Max(8, args.ClientX)}px;top:{Math.Max(8, args.ClientY + menuOffset)}px";
    }

    private void ClosePopover() => Popover = string.Empty;

    private void HandleKeyDown(KeyboardEventArgs args)
    {
        if (args.Key != "Escape") return;
        if (SearchOpen)
        {
            CloseSearch();
            return;
        }
        Popover = string.Empty;
        SourceOpen = false;
        SettingsOpen = false;
        ShortcutsOpen = false;
    }

    private void CloseSearch()
    {
        SearchOpen = false;
        SearchQuery = string.Empty;
        RebuildVisibleRows();
    }

    private async Task HandleKeyboardShortcut(string key, bool shift)
    {
        switch (key.ToLowerInvariant())
        {
            case "z" when shift: Redo(); break;
            case "z": Undo(); break;
            case "y": Redo(); break;
            case "s": await SaveDocumentAsync(saveAs: false); break;
            case "o": await OpenDocumentAsync(); break;
            case "n": await StartNew(); break;
            case "enter" when SelectedRow is int row: AddRowAfter(row); break;
        }
    }

    private void AddRowAfter(int row)
    {
        PushHistory();
        var insertion = Math.Clamp(row + 1, 0, Table.RowCount);
        var copy = Table.Rows.Select(item => item.ToList()).ToList();
        copy.Insert(insertion, Enumerable.Repeat(string.Empty, Table.ColumnCount).ToList());
        Table = new CsvTable(Table.Columns, copy);
        SortColumnIndex = null;
        SelectedRow = insertion;
        SelectedColumn = Table.ColumnCount > 0 ? 0 : null;
        Dirty = true;
        RefreshDerivedData();
    }

    private async Task<bool> ConfirmDiscardAsync(string message)
    {
        try { return await JavaScript.InvokeAsync<bool>("confirm", message); }
        catch (JSException exception)
        {
            AppDiagnostics.Write("Could not display the discard confirmation.", exception);
            return false;
        }
    }

    private async Task OpenDocumentAsync()
    {
        try
        {
            var document = await Host.OpenAsync();
            if (document is null) return;
            var existing = OpenTabs.FirstOrDefault(tab => PathsEqual(tab.DocumentPath, document.Path));
            if (existing is not null)
            {
                SwitchTab(existing.Id);
                ShowToast($"{existing.DocumentName} selected", "success");
                return;
            }

            StoreActiveTab();
            await LoadDocumentAsync(document);
            ActiveTabId = Guid.NewGuid();
            OpenTabs.Add(CaptureActiveTab(ActiveTabId));
            ShowToast($"{DocumentName} opened", "success");
        }
        catch (Exception exception)
        {
            AppDiagnostics.Write("Could not open a CSV document.", exception);
            ShowToast($"Could not open CSV: {exception.Message}", "error");
        }
    }

    private static bool PathsEqual(string? left, string right) =>
        left is not null && string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);

    private Task SaveCurrentDocumentAsync() => SaveDocumentAsync(saveAs: false);

    private Task SaveAsDocumentAsync() => SaveDocumentAsync(saveAs: true);

    private async Task SaveDocumentAsync(bool saveAs)
    {
        try
        {
            var path = await Host.SaveAsync(DocumentPath, DocumentName, Table.ToCsv(), Settings, saveAs);
            if (path is null) return;
            DocumentPath = path;
            DocumentName = Path.GetFileName(path);
            Dirty = false;
            StoreActiveTab();
            ShowToast($"Saved {DocumentName}", "success");
        }
        catch (Exception exception)
        {
            AppDiagnostics.Write("Could not save the CSV document.", exception);
            ShowToast($"Could not save CSV: {exception.Message}", "error");
        }
    }

    private Task StartNew()
    {
        StoreActiveTab();
        Table = new CsvTable(["Column 1"]);
        Settings = Settings with { HiddenColumns = [], ColumnWidths = [] };
        DocumentName = NewUntitledDocumentName();
        DocumentPath = null;
        Dirty = false;
        SearchOpen = false;
        SearchQuery = string.Empty;
        SortColumnIndex = null;
        SortDirection = "asc";
        SelectedRow = null;
        SelectedColumn = null;
        EditingColumnIndex = -1;
        _columnWidths.Clear();
        _undoHistory.Clear();
        _redoHistory.Clear();
        Popover = string.Empty;
        ActiveTabId = Guid.NewGuid();
        RefreshDerivedData();
        OpenTabs.Add(CaptureActiveTab(ActiveTabId));
        Host.SetTitle(DocumentName);
        ShowToast("Fresh sheet created", "success");
        return Task.CompletedTask;
    }

    private string NewUntitledDocumentName()
    {
        var name = "Untitled.csv";
        var suffix = 2;
        while (OpenTabs.Any(tab => tab.DocumentName.Equals(name, StringComparison.OrdinalIgnoreCase)))
            name = $"Untitled {suffix++}.csv";
        return name;
    }

    private async Task CloseTabAsync(Guid id)
    {
        var tab = OpenTabs.FirstOrDefault(openTab => openTab.Id == id);
        if (tab is null) return;
        var isDirty = tab.Id == ActiveTabId ? Dirty : tab.Dirty;
        if (isDirty && !await ConfirmDiscardAsync($"Close unsaved changes to {tab.DocumentName}?")) return;

        var index = OpenTabs.IndexOf(tab);
        OpenTabs.RemoveAt(index);
        if (tab.Id != ActiveTabId) return;
        SearchOpen = false;
        SearchQuery = string.Empty;
        if (OpenTabs.Count == 0)
        {
            await StartNew();
            return;
        }
        ActivateTab(OpenTabs[Math.Min(index, OpenTabs.Count - 1)]);
    }

    private void CancelExit()
    {
        CloseConfirmationOpen = false;
        Host.SetHasUnsavedWork(UnsavedDocumentCount > 0 || _settingsCancellations.Count > 0);
    }

    private async Task DiscardAndExitAsync()
    {
        try
        {
            await CancelPendingSettingsSavesAsync();
            CloseConfirmationOpen = false;
            Host.SetHasUnsavedWork(false);
            Host.CloseApplication();
        }
        catch (Exception exception)
        {
            AppDiagnostics.Write("Could not stop pending sheet settings saves before exit.", exception);
            ShowToast("Could not safely discard pending settings. Keep the app open and try again.", "error");
        }
    }

    private async Task SaveAllAndExitAsync()
    {
        if (_isSavingAll) return;
        _isSavingAll = true;
        await InvokeAsync(StateHasChanged);
        try
        {
            StoreActiveTab();
            await FlushPendingSettingsSavesAsync();
            foreach (var tab in OpenTabs.Where(openTab => openTab.Dirty).ToArray())
            {
                var path = await Host.SaveAsync(tab.DocumentPath, tab.DocumentName, tab.Table.ToCsv(), tab.Settings, saveAs: false);
                if (path is null) return;
                tab.DocumentPath = path;
                tab.DocumentName = Path.GetFileName(path);
                tab.Dirty = false;
            }

            var activeTab = OpenTabs.FirstOrDefault(tab => tab.Id == ActiveTabId);
            if (activeTab is not null) ActivateTab(activeTab);
            CloseConfirmationOpen = false;
            Host.SetHasUnsavedWork(false);
            Host.CloseApplication();
        }
        catch (Exception exception)
        {
            AppDiagnostics.Write("Could not save all open sheets before exit.", exception);
            ShowToast($"Could not save all sheets: {exception.Message}", "error");
        }
        finally
        {
            _isSavingAll = false;
        }
    }

    private async Task FlushPendingSettingsSavesAsync()
    {
        foreach (var (path, pendingSave) in _settingsCancellations.ToArray())
        {
            pendingSave.Cancellation.Cancel();
            await pendingSave.SaveTask;
            await Host.SaveSettingsAsync(path, pendingSave.Settings);
            RemovePendingSettingsSave(path, pendingSave.Cancellation);
        }
    }

    private async Task CancelPendingSettingsSavesAsync()
    {
        var pendingSaves = _settingsCancellations.ToArray();
        foreach (var (_, pendingSave) in pendingSaves) pendingSave.Cancellation.Cancel();
        await Task.WhenAll(pendingSaves.Select(item => item.Value.SaveTask));
        foreach (var (path, pendingSave) in pendingSaves)
            RemovePendingSettingsSave(path, pendingSave.Cancellation);
    }

    private void RemovePendingSettingsSave(string path, CancellationTokenSource cancellation)
    {
        if (_settingsCancellations.TryGetValue(path, out var current)
            && ReferenceEquals(current.Cancellation, cancellation))
            _settingsCancellations.Remove(path);
        cancellation.Dispose();
        Host.SetHasUnsavedWork(UnsavedDocumentCount > 0 || _settingsCancellations.Count > 0);
    }

    private void OpenSource()
    {
        SourceText = Table.ToCsv();
        SourceError = string.Empty;
        SourceOpen = true;
        Popover = string.Empty;
    }

    private void OpenSettings()
    {
        Popover = string.Empty;
        SettingsOpen = true;
    }

    private void OpenShortcuts()
    {
        Popover = string.Empty;
        ShortcutsOpen = true;
    }

    private void CloseSource() => SourceOpen = false;

    private void CloseSettings() => SettingsOpen = false;

    private void CloseShortcuts() => ShortcutsOpen = false;

    private void SetSourceText(string value) => SourceText = value;

    private void SetEditingColumnName(string value) => EditingColumnName = value;

    private async Task ApplySourceAsync()
    {
        try
        {
            var parsed = await Task.Run(() => CsvTable.Parse(SourceText));
            PushHistory();
            Table = parsed;
            Settings = Settings with { HiddenColumns = Settings.HiddenColumns.Where(index => index < Table.ColumnCount).ToList(), ColumnWidths = [] };
            _columnWidths.Clear();
            SortColumnIndex = null;
            SelectedRow = null;
            SelectedColumn = null;
            Dirty = true;
            SourceOpen = false;
            RefreshDerivedData();
            ShowToast("Source applied to the sheet", "success");
        }
        catch (FormatException exception)
        {
            SourceError = exception.Message;
        }
    }

    private void UpdateSetting(DocumentSidecar settings)
    {
        Settings = SanitizeSettings(settings with { ColumnWidths = _columnWidths.ToDictionary(pair => pair.Key, pair => pair.Value) });
        ScheduleSettingsSave();
    }

    private void UpdateRowHeight(string? value)
    {
        if (!int.TryParse(value, out var height)) return;
        UpdateSetting(Settings with { RowHeight = Math.Clamp(height, 24, 64) });
    }

    private void ScheduleSettingsSave()
    {
        if (DocumentPath is null) return;
        var path = DocumentPath;
        if (_settingsCancellations.TryGetValue(path, out var previous))
        {
            previous.Cancellation.Cancel();
            previous.Cancellation.Dispose();
        }
        var cancellation = new CancellationTokenSource();
        var saveTask = SaveSettingsAfterDelay(path, Settings, cancellation);
        _settingsCancellations[path] = (cancellation, Settings, saveTask);
    }

    private async Task SaveSettingsAfterDelay(string path, DocumentSidecar settings, CancellationTokenSource cancellation)
    {
        try
        {
            await Task.Delay(220, cancellation.Token);
            await Host.SaveSettingsAsync(path, settings, cancellation.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception exception)
        {
            AppDiagnostics.Write("Could not persist document settings.", exception);
        }
        finally
        {
            if (_settingsCancellations.TryGetValue(path, out var current) && ReferenceEquals(current.Cancellation, cancellation))
                _settingsCancellations.Remove(path);
            cancellation.Dispose();
            Host.SetHasUnsavedWork(UnsavedDocumentCount > 0 || _settingsCancellations.Count > 0);
        }
    }

    private void PushHistory()
    {
        AddUndoEntry(SheetHistoryEntry.ForSnapshot(CaptureSnapshot()));
        _redoHistory.Clear();
    }

    private void PushCellHistory(int row, int column, string previousValue, string nextValue)
    {
        AddUndoEntry(SheetHistoryEntry.ForCellChange(row, column, previousValue, nextValue));
        _redoHistory.Clear();
    }

    private void AddUndoEntry(SheetHistoryEntry entry)
    {
        _undoHistory.Add(entry);
        if (_undoHistory.Count > 120) _undoHistory.RemoveAt(0);
    }

    private SheetSnapshot CaptureSnapshot() => new(Table.Clone(), Settings, _columnWidths.ToDictionary(pair => pair.Key, pair => pair.Value), SortColumnIndex, SortDirection, SelectedRow, SelectedColumn);

    private void RestoreSnapshot(SheetSnapshot snapshot)
    {
        Table = snapshot.Table.Clone();
        Settings = snapshot.Settings;
        _columnWidths = snapshot.ColumnWidths.ToDictionary(pair => pair.Key, pair => pair.Value);
        SortColumnIndex = snapshot.SortColumnIndex;
        SortDirection = snapshot.SortDirection;
        SelectedRow = snapshot.SelectedRow;
        SelectedColumn = snapshot.SelectedColumn;
        Dirty = true;
        RefreshDerivedData();
    }

    private void Undo()
    {
        if (_undoHistory.Count == 0) return;
        var entry = _undoHistory[^1];
        _undoHistory.RemoveAt(_undoHistory.Count - 1);
        if (entry.Snapshot is not null)
        {
            _redoHistory.Add(SheetHistoryEntry.ForSnapshot(CaptureSnapshot()));
            RestoreSnapshot(entry.Snapshot);
            return;
        }
        _redoHistory.Add(entry);
        ApplyCellChange(entry.Row, entry.Column, entry.PreviousValue!);
    }

    private void Redo()
    {
        if (_redoHistory.Count == 0) return;
        var entry = _redoHistory[^1];
        _redoHistory.RemoveAt(_redoHistory.Count - 1);
        if (entry.Snapshot is not null)
        {
            AddUndoEntry(SheetHistoryEntry.ForSnapshot(CaptureSnapshot()));
            RestoreSnapshot(entry.Snapshot);
            return;
        }
        AddUndoEntry(entry);
        ApplyCellChange(entry.Row, entry.Column, entry.NextValue!);
    }

    private void ShowToast(string message, string kind = "")
    {
        _toastCancellation?.Cancel();
        _toastCancellation?.Dispose();
        _toastCancellation = new CancellationTokenSource();
        ToastMessage = message;
        ToastKind = kind;
        _ = ClearToastAfterDelay(_toastCancellation.Token);
    }

    private async Task ClearToastAfterDelay(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(2500, cancellationToken);
            await InvokeAsync(() => { ToastMessage = string.Empty; StateHasChanged(); });
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
    }

    private async Task DownloadBlankCsv()
    {
        Popover = string.Empty;
        try
        {
            var path = await Host.SaveAsync(null, "blank.csv", "Column 1\r\n", DocumentSidecar.Default, saveAs: true);
            if (path is not null) ShowToast("Blank CSV created", "success");
        }
        catch (Exception exception) { ShowToast($"Could not create CSV: {exception.Message}", "error"); }
    }

    private void RegisterAssociation()
    {
        Popover = string.Empty;
        var result = Host.RegisterCsvAssociation();
        ShowToast(result == 0 ? "Siesvy is ready to open CSV files." : "Could not update the CSV open-with choice.", result == 0 ? "success" : "error");
    }

    private void ShowAbout()
    {
        Popover = string.Empty;
        ShowToast("Siesvy CSV Studio · version 1.0");
    }

    [JSInvokable]
    public Task SetColumnWidth(int index, double width) => InvokeAsync(() =>
    {
        if (index < 0 || index >= Table.ColumnCount) return;
        _columnWidths[index] = Math.Clamp((int)Math.Round(width), 90, 1000);
        Settings = Settings with { ColumnWidths = _columnWidths.ToDictionary(pair => pair.Key, pair => pair.Value) };
        ScheduleSettingsSave();
        StateHasChanged();
    });

    [JSInvokable]
    public Task AutoFitColumn(int index) => InvokeAsync(() =>
    {
        if (index < 0 || index >= Table.ColumnCount) return;
        _columnWidths[index] = AutoFitColumnWidth(index);
        Settings = Settings with { ColumnWidths = _columnWidths.ToDictionary(pair => pair.Key, pair => pair.Value) };
        ScheduleSettingsSave();
        StateHasChanged();
    });

    [JSInvokable]
    public Task OpenSearch() => InvokeAsync(() =>
    {
        SearchOpen = true;
        SearchQuery = string.Empty;
        RebuildVisibleRows();
        _focusSearchOnRender = true;
        StateHasChanged();
    });

    [JSInvokable]
    public Task Search(string query) => InvokeAsync(() =>
    {
        if (!SearchOpen) return;
        SearchQuery = query;
        RebuildVisibleRows();
        StateHasChanged();
    });

    [JSInvokable]
    public Task KeyboardShortcut(string key, bool shift) => InvokeAsync(async () =>
    {
        await HandleKeyboardShortcut(key, shift);
        StateHasChanged();
    });

    [JSInvokable]
    public Task CellFocused(int row, int column) => InvokeAsync(() =>
    {
        if (!IsCell(row, column)) return;
        SelectCell(row, column);
        StateHasChanged();
    });

    [JSInvokable]
    public Task CellEdited(int row, int column, string value) => InvokeAsync(() =>
    {
        if (!IsCell(row, column)) return;
        ChangeCell(row, column, value);
        StateHasChanged();
    });

    private bool IsCell(int row, int column) =>
        row >= 0 && row < Table.RowCount && column >= 0 && column < Table.ColumnCount;

    [JSInvokable]
    public Task PasteCells(int row, int column, string text) => InvokeAsync(() =>
    {
        if (!IsCell(row, column)) return;
        var rows = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        if (rows.Length == 1 && !rows[0].Contains('\t')) return;
        PushHistory();
        var cells = rows.Select(line => line.Split('\t')).ToArray();
        var allRows = Table.Rows.Select(item => item.ToList()).ToList();
        for (var rowOffset = 0; rowOffset < cells.Length; rowOffset++)
        {
            var targetRow = row + rowOffset;
            if (targetRow >= allRows.Count) allRows.Add(Enumerable.Repeat(string.Empty, Table.ColumnCount).ToList());
            for (var columnOffset = 0; columnOffset < cells[rowOffset].Length && column + columnOffset < Table.ColumnCount; columnOffset++)
                allRows[targetRow][column + columnOffset] = cells[rowOffset][columnOffset];
        }
        Table = new CsvTable(Table.Columns, allRows);
        Dirty = true;
        RefreshDerivedData();
        ShowToast($"{cells.Length} row{(cells.Length == 1 ? "" : "s")} pasted", "success");
        StateHasChanged();
    });

    public async ValueTask DisposeAsync()
    {
        _toastCancellation?.Cancel();
        _toastCancellation?.Dispose();
        foreach (var pendingSave in _settingsCancellations.Values)
        {
            pendingSave.Cancellation.Cancel();
            pendingSave.Cancellation.Dispose();
        }
        _settingsCancellations.Clear();
        if (_resizeModule is not null)
        {
            try
            {
                if (_selfReference is not null) await _resizeModule.InvokeVoidAsync("unbind", _selfReference);
                await _resizeModule.DisposeAsync();
            }
            catch (JSDisconnectedException) { }
        }
        _selfReference?.Dispose();
    }
}
