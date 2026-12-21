using AwesomeAssertions;
using Siesvy.Documents;
using Xunit;

namespace Siesvy.Tests;

public sealed class DocumentSidecarTests
{
    [Fact]
    public async Task SaveAndLoadAsync_CsvAndSettings_RoundTripTogether()
    {
        var directory = CreateTemporaryDirectory();
        var path = Path.Combine(directory, "records.csv");
        var settings = new DocumentSidecar
        {
            LayoutVersion = 2,
            Theme = "monokai-pro",
            HiddenColumns = [1, 3],
            ColumnWidths = new() { [1] = 320, [3] = 184 },
            WrapText = true,
            AutoWidth = false,
            AutoHeight = true,
            ShowRowNumbers = false,
            RowHeight = 56
        };

        try
        {
            await CsvDocumentStore.SaveAsync(path, "id,name\n1,Ada", settings, TestContext.Current.CancellationToken);
            var loaded = await CsvDocumentStore.LoadAsync(path, TestContext.Current.CancellationToken);

            loaded.Csv.Should().Be("id,name\n1,Ada");
            loaded.Settings.Should().BeEquivalentTo(settings);
            File.Exists(CsvDocumentStore.GetSidecarPath(path)).Should().BeTrue();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task LoadAsync_WithoutSidecar_UsesDefaults()
    {
        var directory = CreateTemporaryDirectory();
        var path = Path.Combine(directory, "plain.csv");
        await File.WriteAllTextAsync(path, "a,b", TestContext.Current.CancellationToken);

        try
        {
            var loaded = await CsvDocumentStore.LoadAsync(path, TestContext.Current.CancellationToken);

            loaded.Csv.Should().Be("a,b");
            loaded.Settings.Should().BeEquivalentTo(DocumentSidecar.Default);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task LoadAsync_LegacySidecar_MigratesToCompactAutoFitRows()
    {
        var directory = CreateTemporaryDirectory();
        var path = Path.Combine(directory, "legacy.csv");
        await File.WriteAllTextAsync(path, "a,b", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(CsvDocumentStore.GetSidecarPath(path),
            "{\"autoHeight\":false,\"rowHeight\":36}", TestContext.Current.CancellationToken);

        try
        {
            var loaded = await CsvDocumentStore.LoadAsync(path, TestContext.Current.CancellationToken);

            loaded.Settings.AutoHeight.Should().BeTrue();
            loaded.Settings.RowHeight.Should().Be(24);
            loaded.Settings.LayoutVersion.Should().Be(2);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task LoadAsync_SidecarWithUnsafePresentationValues_SanitizesSettings()
    {
        var directory = CreateTemporaryDirectory();
        var path = Path.Combine(directory, "custom.csv");
        await File.WriteAllTextAsync(path, "a,b", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(CsvDocumentStore.GetSidecarPath(path),
            "{\"layoutVersion\":2,\"theme\":\"\",\"hiddenColumns\":[-1,0,0,2],\"columnWidths\":{\"-1\":55,\"0\":10,\"2\":8000},\"rowHeight\":900}",
            TestContext.Current.CancellationToken);

        try
        {
            var loaded = await CsvDocumentStore.LoadAsync(path, TestContext.Current.CancellationToken);

            loaded.Settings.Theme.Should().Be("monokai-pro");
            loaded.Settings.HiddenColumns.Should().Equal(0, 2);
            loaded.Settings.ColumnWidths.Should().BeEquivalentTo(new Dictionary<int, int> { [0] = 90, [2] = 1000 });
            loaded.Settings.RowHeight.Should().Be(120);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task SaveSettingsAsync_UpdatesOnlySidecarAndLeavesCsvContentUntouched()
    {
        var directory = CreateTemporaryDirectory();
        var path = Path.Combine(directory, "editable.csv");
        const string csv = "a,b\n1,2";
        await File.WriteAllTextAsync(path, csv, TestContext.Current.CancellationToken);

        try
        {
            await CsvDocumentStore.SaveSettingsAsync(path, new DocumentSidecar { Theme = "paper", WrapText = true },
                TestContext.Current.CancellationToken);
            var loaded = await CsvDocumentStore.LoadAsync(path, TestContext.Current.CancellationToken);

            loaded.Csv.Should().Be(csv);
            loaded.Settings.Theme.Should().Be("paper");
            loaded.Settings.WrapText.Should().BeTrue();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void GetSidecarPath_AppendsDedicatedSuffixToFullCsvPath()
    {
        var path = Path.Combine("somewhere", "budget.csv");

        var sidecar = CsvDocumentStore.GetSidecarPath(path);

        sidecar.Should().Be($"{Path.GetFullPath(path)}.siesvy.json");
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"siesvy-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}
