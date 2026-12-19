using System.Text;

namespace Siesvy;

/// <summary>A rectangular CSV sheet. The first record is the header; rows contain data only.</summary>
public sealed class CsvTable
{
    private readonly List<string> _columns;
    private readonly List<List<string>> _rows;

    public CsvTable(IEnumerable<string> columns, IEnumerable<IEnumerable<string>>? rows = null)
    {
        _columns = columns.Select(value => value ?? string.Empty).ToList();
        _rows = rows?.Select(row => row.Select(value => value ?? string.Empty).ToList()).ToList() ?? [];
        foreach (var row in _rows)
        {
            if (row.Count > _columns.Count)
                throw new ArgumentException("Every row must have no more cells than there are columns.", nameof(rows));
            while (row.Count < _columns.Count)
                row.Add(string.Empty);
        }
    }

    public IReadOnlyList<string> Columns => _columns;
    public IReadOnlyList<IReadOnlyList<string>> Rows => _rows;
    public int RowCount => _rows.Count;
    public int ColumnCount => _columns.Count;

    public string GetCell(int row, int column) => _rows[row][column];

    public void SetCell(int row, int column, string value) => _rows[row][column] = value ?? string.Empty;

    public CsvTable Clone() => new(_columns, _rows);

    public static CsvTable Parse(string csv)
    {
        ArgumentNullException.ThrowIfNull(csv);
        var records = ParseRecords(csv);
        if (records.Count == 0)
            return new CsvTable([]);

        var width = records.Max(record => record.Count);
        var columns = records[0];
        while (columns.Count < width)
            columns.Add($"Column {columns.Count + 1}");

        var rows = records.Skip(1).Select(record =>
        {
            while (record.Count < width)
                record.Add(string.Empty);
            return record;
        });
        return new CsvTable(columns, rows);
    }

    public string ToCsv()
    {
        var records = new List<IReadOnlyList<string>> { _columns };
        records.AddRange(_rows);
        return string.Join("\r\n", records.Select(record => string.Join(',', record.Select(Escape))));
    }

    public void AddRow(IEnumerable<string>? values = null)
    {
        var row = values?.Select(value => value ?? string.Empty).Take(_columns.Count).ToList() ?? [];
        while (row.Count < _columns.Count)
            row.Add(string.Empty);
        _rows.Add(row);
    }

    public void AddColumn(string? name = null)
    {
        var label = string.IsNullOrWhiteSpace(name) ? NextColumnName() : name.Trim();
        _columns.Add(label);
        foreach (var row in _rows)
            row.Add(string.Empty);
    }

    public void DeleteRow(int index) => _rows.RemoveAt(index);

    public void DeleteColumn(int index)
    {
        if (_columns.Count <= 1)
            throw new InvalidOperationException("A sheet must keep at least one column.");
        _columns.RemoveAt(index);
        foreach (var row in _rows)
            row.RemoveAt(index);
    }

    public void MoveRow(int from, int to)
    {
        ValidateMove(from, to, _rows.Count, nameof(from));
        if (from == to) return;
        var row = _rows[from];
        _rows.RemoveAt(from);
        _rows.Insert(to, row);
    }

    public void MoveColumn(int from, int to)
    {
        ValidateMove(from, to, _columns.Count, nameof(from));
        if (from == to) return;
        Move(_columns, from, to);
        foreach (var row in _rows)
            Move(row, from, to);
    }

    private string NextColumnName()
    {
        var number = 1;
        while (_columns.Contains($"Column {number}", StringComparer.OrdinalIgnoreCase)) number++;
        return $"Column {number}";
    }

    private static void Move<T>(List<T> list, int from, int to)
    {
        var item = list[from];
        list.RemoveAt(from);
        list.Insert(to, item);
    }

    private static void ValidateMove(int from, int to, int count, string parameterName)
    {
        if (from < 0 || from >= count) throw new ArgumentOutOfRangeException(parameterName);
        if (to < 0 || to >= count) throw new ArgumentOutOfRangeException(nameof(to));
    }

    private static string Escape(string value)
    {
        if (value.IndexOfAny([',', '"', '\r', '\n']) < 0 && value == value.Trim()) return value;
        return $"\"{value.Replace("\"", "\"\"")}\"";
    }

    private static List<List<string>> ParseRecords(string csv)
    {
        var records = new List<List<string>>();
        if (csv.Length == 0) return records;
        var record = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        var justClosedQuote = false;
        var touched = false;

        for (var index = 0; index < csv.Length; index++)
        {
            var character = csv[index];
            if (quoted)
            {
                if (character == '"')
                {
                    if (index + 1 < csv.Length && csv[index + 1] == '"')
                    {
                        field.Append('"');
                        index++;
                    }
                    else
                    {
                        quoted = false;
                        justClosedQuote = true;
                    }
                }
                else field.Append(character);
                touched = true;
                continue;
            }

            if (justClosedQuote && character is not (',' or '\r' or '\n'))
                throw new FormatException($"Unexpected character after a quoted CSV field at position {index}.");

            if (character == '"')
            {
                if (field.Length != 0) throw new FormatException($"Unexpected quote in an unquoted CSV field at position {index}.");
                quoted = true;
                touched = true;
            }
            else if (character == ',')
            {
                record.Add(field.ToString());
                field.Clear();
                justClosedQuote = false;
                touched = true;
            }
            else if (character is '\r' or '\n')
            {
                if (character == '\r' && index + 1 < csv.Length && csv[index + 1] == '\n') index++;
                record.Add(field.ToString());
                records.Add(record);
                record = [];
                field.Clear();
                justClosedQuote = false;
                touched = false;
            }
            else
            {
                field.Append(character);
                touched = true;
            }
        }

        if (quoted) throw new FormatException("CSV input ended inside a quoted field.");
        if (touched || field.Length > 0 || justClosedQuote || record.Count > 0)
        {
            record.Add(field.ToString());
            records.Add(record);
        }
        return records;
    }
}
