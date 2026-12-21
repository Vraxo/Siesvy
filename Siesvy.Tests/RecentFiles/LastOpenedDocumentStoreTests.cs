using AwesomeAssertions;
using Siesvy.RecentFiles;
using Xunit;

namespace Siesvy.Tests;

public sealed class LastOpenedDocumentStoreTests
{
    [Fact]
    public void SaveAndLoad_ExistingCsv_RemembersAbsoluteDocumentPath()
    {
        var directory = CreateTemporaryDirectory();
        var csvPath = Path.Combine(directory, "customers.csv");
        var preferences = Path.Combine(directory, "preferences");
        File.WriteAllText(csvPath, "id,name\n1,Ada");

        try
        {
            LastOpenedDocumentStore.Save(preferences, csvPath);

            var lastOpened = LastOpenedDocumentStore.Load(preferences);

            lastOpened.Should().Be(Path.GetFullPath(csvPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Load_WithoutPreferenceFile_ReturnsNull()
    {
        var directory = CreateTemporaryDirectory();

        try
        {
            var lastOpened = LastOpenedDocumentStore.Load(directory);

            lastOpened.Should().BeNull();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Load_WhenRememberedCsvNoLongerExists_ReturnsNull()
    {
        var directory = CreateTemporaryDirectory();
        var preferences = Path.Combine(directory, "preferences");
        Directory.CreateDirectory(preferences);
        File.WriteAllText(Path.Combine(preferences, "last-opened.txt"), Path.Combine(directory, "missing.csv"));

        try
        {
            var lastOpened = LastOpenedDocumentStore.Load(preferences);

            lastOpened.Should().BeNull();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"siesvy-last-opened-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}
