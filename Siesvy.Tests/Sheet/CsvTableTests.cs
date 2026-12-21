using AwesomeAssertions;
using Siesvy.Sheet;
using Xunit;

namespace Siesvy.Tests;

public sealed class CsvTableTests
{
    [Fact]
    public void Parse_QuotedSeparatorsAndEscapedQuotes_PreservesFieldValues()
    {
        const string csv = "Name,Note\r\nAda,\"Likes, commas\"\r\nGrace,\"Said \"\"hello\"\"\"";

        var table = CsvTable.Parse(csv);

        table.Columns.Should().Equal("Name", "Note");
        table.GetCell(0, 1).Should().Be("Likes, commas");
        table.GetCell(1, 1).Should().Be("Said \"hello\"");
    }

    [Fact]
    public void Parse_MultilineQuotedField_PreservesNewlines()
    {
        const string csv = "id,description\n1,\"first line\nsecond line\"";

        var table = CsvTable.Parse(csv);

        table.GetCell(0, 1).Should().Be("first line\nsecond line");
    }

    [Fact]
    public void Parse_RaggedRecords_PadsCellsAndNamesExtraColumns()
    {
        var table = CsvTable.Parse("id,name\n1,Ada,extra\n2");

        table.Columns.Should().Equal("id", "name", "Column 3");
        table.Rows.Should().HaveCount(2);
        table.GetCell(1, 1).Should().BeEmpty();
        table.GetCell(1, 2).Should().BeEmpty();
    }

    [Fact]
    public void Parse_EmptyInput_ReturnsEmptySheet()
    {
        var table = CsvTable.Parse(string.Empty);

        table.ColumnCount.Should().Be(0);
        table.RowCount.Should().Be(0);
    }

    [Fact]
    public void Parse_TrailingEmptyFieldsAndFinalNewline_PreservesShape()
    {
        var table = CsvTable.Parse("a,b,\r\n1,2,\r\n");

        table.ColumnCount.Should().Be(3);
        table.RowCount.Should().Be(1);
        table.GetCell(0, 2).Should().BeEmpty();
    }

    [Theory]
    [InlineData("a,\"unfinished")]
    [InlineData("a\"b,c")]
    [InlineData("a,\"closed\"x")]
    public void Parse_MalformedQuoting_ThrowsFormatException(string csv)
    {
        var act = () => CsvTable.Parse(csv);

        act.Should().Throw<FormatException>();
    }

    [Fact]
    public void ToCsv_FieldsNeedEscaping_EmitsRfc4180QuotedFields()
    {
        var table = new CsvTable(["plain", "with,comma", "quote"], [["  padded  ", "line\nbreak", "say \"hi\""]]);

        var csv = table.ToCsv();

        const string quote = "\"";
        const string expected = $"plain,{quote}with,comma{quote},quote\r\n{quote}  padded  {quote},{quote}line\nbreak{quote},{quote}say {quote}{quote}hi{quote}{quote}{quote}";

        csv.Should().Be(expected);
    }

    [Fact]
    public void ToCsv_ThenParse_RoundTripsValues()
    {
        var original = new CsvTable(["a", "b"], [["one", "two, too"], ["line\nnext", "quote \" value"]]);

        var parsed = CsvTable.Parse(original.ToCsv());

        parsed.Columns.Should().Equal(original.Columns);
        parsed.Rows.Should().BeEquivalentTo(original.Rows);
    }

    [Fact]
    public void MoveColumn_ReordersHeaderAndEveryCellTogether()
    {
        var table = new CsvTable(["A", "B", "C"], [["a1", "b1", "c1"], ["a2", "b2", "c2"]]);

        table.MoveColumn(0, 2);

        table.Columns.Should().Equal("B", "C", "A");
        table.Rows[0].Should().Equal("b1", "c1", "a1");
        table.Rows[1].Should().Equal("b2", "c2", "a2");
    }

    [Fact]
    public void MoveRow_ReordersOnlySelectedRecords()
    {
        var table = new CsvTable(["id"], [["one"], ["two"], ["three"]]);

        table.MoveRow(2, 0);

        table.Rows.Select(row => row[0]).Should().Equal("three", "one", "two");
    }

    [Fact]
    public void DeleteColumn_RemovesHeaderAndMatchingCells()
    {
        var table = new CsvTable(["A", "B"], [["1", "2"]]);

        table.DeleteColumn(0);

        table.Columns.Should().Equal("B");
        table.GetCell(0, 0).Should().Be("2");
    }

    [Fact]
    public void DeleteColumn_LastColumn_ThrowsAndKeepsSheetValid()
    {
        var table = new CsvTable(["only"], [["value"]]);

        var act = () => table.DeleteColumn(0);

        act.Should().Throw<InvalidOperationException>();
        table.ColumnCount.Should().Be(1);
    }

    [Fact]
    public void AddRowAndColumn_KeepRectangularShape()
    {
        var table = new CsvTable(["Name"]);

        table.AddRow(["Ada"]);
        table.AddColumn("Role");
        table.AddRow(["Grace", "Engineer"]);

        table.Columns.Should().Equal("Name", "Role");
        table.Rows.Should().BeEquivalentTo(new[] { new[] { "Ada", "" }, new[] { "Grace", "Engineer" } });
    }

    [Fact]
    public void MoveRow_InvalidIndex_ThrowsWithoutChangingRows()
    {
        var table = new CsvTable(["id"], [["first"], ["second"]]);

        var act = () => table.MoveRow(0, 2);

        act.Should().Throw<ArgumentOutOfRangeException>();
        table.Rows.Select(row => row[0]).Should().Equal("first", "second");
    }
}
