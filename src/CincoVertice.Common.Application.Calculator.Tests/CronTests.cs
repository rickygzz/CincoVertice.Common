using Xunit;

namespace CincoVertice.Common.Application.Calculator.Tests;

/// <summary>On Thursday 2026-01-15 at 16:00 UTC, 10:00 in Mexico City (UTC-6 all year), the local time zone.</summary>
public class CronTests
{
    private static readonly DateTimeOffset _now = new(2026, 1, 15, 16, 0, 0, TimeSpan.Zero);

    private readonly ExpressionCalculator _calculator = new(new FixedClock(_now, "America/Mexico_City"));

    [Theory]
    [InlineData("*/5 * * * *", "Every 5 minutes. Next: Thu 2026-01-15 10:05, 10:10, 10:15 (local time)")]
    [InlineData("* * * * *", "Every minute. Next: Thu 2026-01-15 10:01, 10:02, 10:03 (local time)")]
    [InlineData(
        "0 9 * * MON-FRI",
        "At 09:00, on Monday through Friday. "
        + "Next: Fri 2026-01-16 09:00, Mon 2026-01-19 09:00, Tue 2026-01-20 09:00 (local time)")]
    [InlineData(
        "30 8,12,17 * * *",
        "At 08:30, 12:30 and 17:30. Next: Thu 2026-01-15 12:30, 17:30, Fri 2026-01-16 08:30 (local time)")]
    [InlineData(
        "15 * * * *",
        "Every hour at :15. Next: Thu 2026-01-15 10:15, 11:15, 12:15 (local time)")]
    [InlineData(
        "*/10 9-17 * * *",
        "Every 10 minutes from 09:00 to 17:59. Next: Thu 2026-01-15 10:10, 10:20, 10:30 (local time)")]
    [InlineData(
        "0 0 1,15 * *",
        "At 00:00, on days 1 and 15 of the month. "
        + "Next: Sun 2026-02-01 00:00, Sun 2026-02-15 00:00, Sun 2026-03-01 00:00 (local time)")]
    [InlineData(
        "0 12 * JAN,JUL *",
        "At 12:00, in January and July. Next: Thu 2026-01-15 12:00, Fri 2026-01-16 12:00, Sat 2026-01-17 12:00 "
        + "(local time)")]
    [InlineData(
        "0 0 13 * 5",
        "At 00:00, on day 13 of the month or on Friday. "
        + "Next: Fri 2026-01-16 00:00, Fri 2026-01-23 00:00, Fri 2026-01-30 00:00 (local time)")]
    [InlineData("0 0 30 2 *", "At 00:00, on day 30 of the month, in February. It never runs: no date matches")]
    [InlineData("@reboot", "When the computer starts")]
    public void Cron_OfUnix_IsWhatItDoes_AndWhenNext_InLocalTime(string expression, string expected)
    {
        // Act / Assert
        Assert.Equal(expected, _calculator.Calculate($"cron(\"{expression}\")").Text);
    }

    [Theory]
    [InlineData("0 */15 * * * *", "Every 15 minutes. Next: Thu 2026-01-15 16:15:00, 16:30:00, 16:45:00 (UTC)")]
    [InlineData(
        "0 30 9 * * 1-5",
        "At 09:30, on Monday through Friday. "
        + "Next: Fri 2026-01-16 09:30:00, Mon 2026-01-19 09:30:00, Tue 2026-01-20 09:30:00 (UTC)")]
    [InlineData("*/10 * * * * *", "Every 10 seconds. Next: Thu 2026-01-15 16:00:10, 16:00:20, 16:00:30 (UTC)")]
    [InlineData("15 30 9 * * *", "At 09:30:15. Next: Fri 2026-01-16 09:30:15, Sat 2026-01-17 09:30:15, "
        + "Sun 2026-01-18 09:30:15 (UTC)")]
    [InlineData(
        "0 0 0 13 * 5",
        "At 00:00, on day 13 of the month, if it's Friday. "
        + "Next: Fri 2026-02-13 00:00:00, Fri 2026-03-13 00:00:00, Fri 2026-11-13 00:00:00 (UTC)")]
    public void Cron_OfAzureFunctions_HasSeconds_RunsInUtc_AndOnDaysMatchingBoth(string expression, string expected)
    {
        // Act / Assert
        Assert.Equal(expected, _calculator.Calculate($"cron(\"{expression}\")").Text);
    }

    [Fact]
    public void Cron_MacroDaily_IsMidnight()
    {
        // Act / Assert
        Assert.StartsWith(
            "At 00:00. Next: Fri 2026-01-16 00:00",
            _calculator.Calculate("cron(\"@daily\")").Text);
    }

    [Theory]
    [InlineData("* * * *", "A cron expression has 5 fields")]
    [InlineData("60 * * * *", "In the minute field, '60' isn't from 0 to 59")]
    [InlineData("0 25 * * *", "In the hour field, '25' isn't from 0 to 23")]
    [InlineData("0 0 * FOO *", "In the month field, 'FOO' isn't from 1 to 12")]
    [InlineData("*/0 * * * *", "In the minute field, the step of '*/0' isn't a whole number above 0")]
    [InlineData("0 17-9 * * *", "In the hour field, '17-9' goes backwards")]
    public void Cron_OfWhatIsntOne_SaysWhatsWrong(string expression, string message)
    {
        // Act
        var error = Assert.Throws<ExpressionException>(() => _calculator.Calculate($"cron(\"{expression}\")"));

        // Assert
        Assert.StartsWith(message, error.Message);
    }
}
