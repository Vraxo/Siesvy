namespace Siesvy.Sheet.Components;

internal sealed record SheetHistoryEntry(
    SheetSnapshot? Snapshot,
    int Row,
    int Column,
    string? PreviousValue,
    string? NextValue)
{
    public static SheetHistoryEntry ForSnapshot(SheetSnapshot snapshot) =>
        new(snapshot, -1, -1, null, null);

    public static SheetHistoryEntry ForCellChange(int row, int column, string previousValue, string nextValue) =>
        new(null, row, column, previousValue, nextValue);
}
