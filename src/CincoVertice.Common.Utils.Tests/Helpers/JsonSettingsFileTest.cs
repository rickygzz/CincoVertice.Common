using CincoVertice.Common.Utils.Helpers;
using Xunit;

namespace CincoVertice.Common.Utils.Tests.Helpers;

public sealed class JsonSettingsFileTest : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "JsonSettingsFileTest_" + Guid.NewGuid());

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void Write_ThenRead_GivesTheSettingsBack_InCamelCase_EnumsByName()
    {
        // Arrange
        string path = Path.Combine(_folder, "config", "tool.json");

        // Act
        bool written = JsonSettingsFile.Write(path, new Settings("trip", DayOfWeek.Saturday, true));

        // Assert
        Assert.True(written);
        Assert.Equal(new Settings("trip", DayOfWeek.Saturday, true), JsonSettingsFile.Read<Settings>(path));
        string text = File.ReadAllText(path);
        Assert.Contains("\"name\": \"trip\"", text, StringComparison.Ordinal);
        Assert.Contains("\"day\": \"Saturday\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_TakesComments_TrailingCommas_AndEnumsAsNumbers()
    {
        // Arrange
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, "tool.json");
        File.WriteAllText(path, "{\n  // the trip\n  \"name\": \"trip\",\n  \"day\": 6,\n}");

        // Act
        Settings? settings = JsonSettingsFile.Read<Settings>(path);

        // Assert
        Assert.Equal(new Settings("trip", DayOfWeek.Saturday), settings);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{ not json")]
    public void Read_NoFileOrABrokenOne_IsNone(string? text)
    {
        // Arrange
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, "tool.json");

        if (text is not null)
        {
            File.WriteAllText(path, text);
        }

        // Act & Assert
        Assert.Null(JsonSettingsFile.Read<Settings>(path));
    }

    [Fact]
    public void Write_WhereItCant_SaysSo()
    {
        // Arrange: the file's folder is a file
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "config"), string.Empty);

        // Act & Assert
        Assert.False(JsonSettingsFile.Write(Path.Combine(_folder, "config", "tool.json"), new Settings("trip")));
    }

    private sealed record Settings(string Name, DayOfWeek Day = DayOfWeek.Monday, bool IsOn = false);
}
