using Xunit;

namespace CincoVertice.Common.Application.Calculator.Tests;

/// <summary>Read in Mexico City, UTC-6 all year.</summary>
public class UnixTimeTests
{
    private static readonly DateTimeOffset _now = new(2026, 1, 15, 16, 0, 0, TimeSpan.Zero);

    private readonly ExpressionCalculator _calculator = new(new FixedClock(_now, "America/Mexico_City"));

    [Theory]
    [InlineData("unix(1700000000)", "2023-11-14 22:13:20 UTC, 2023-11-14 16:13:20 local (Tuesday)")]
    [InlineData(
        "unix(1700000000123)",
        "2023-11-14 22:13:20.123 UTC, 2023-11-14 16:13:20.123 local (Tuesday), read as milliseconds")]
    [InlineData("unix(0)", "1970-01-01 00:00:00 UTC, 1969-12-31 18:00:00 local (Wednesday)")]
    public void Unix_OfANumber_IsTheDateAndTime_InUtcAndHere(string expression, string expected)
    {
        // Act / Assert
        Assert.Equal(expected, _calculator.Calculate(expression).Text);
    }

    [Theory]
    [InlineData("unix(\"2023-11-14 22:13:20\")", "1700000000")]
    [InlineData("unix(\"2023-11-14T22:13:20Z\")", "1700000000")]
    [InlineData("unix(\"2023-11-14T16:13:20-06:00\")", "1700000000")]
    [InlineData("unix(\"2023-11-14 22:13:20.5\")", "1700000000.5")]
    [InlineData("unix(2023-11-14)", "1699920000")]
    public void Unix_OfADate_IsTheNumber_InUtcWhenItSaysNoOffset(string expression, string expected)
    {
        // Act / Assert
        Assert.Equal(expected, _calculator.Calculate(expression).Text);
    }

    [Fact]
    public void Unix_OfNothing_IsNow()
    {
        // Act / Assert
        Assert.Equal(_now.ToUnixTimeSeconds().ToString(), _calculator.Calculate("unix()").Text);
    }

    [Theory]
    [InlineData("unix(\"soon\")", "'soon' isn't a date and time")]
    [InlineData("unix(1, 2)", "Function 'unix' expects 1 argument")]
    [InlineData("unix(99999999999999999999)", "That's too far from 1970 to be a date")]
    public void Unix_OfWhatIsntATime_SaysSo(string expression, string message)
    {
        // Act
        var error = Assert.Throws<ExpressionException>(() => _calculator.Calculate(expression));

        // Assert
        Assert.StartsWith(message, error.Message);
    }
}
