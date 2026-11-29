using Xunit;

namespace CincoVertice.Common.Application.Calculator.Tests;

public class PastedNumbersPercentsAndTimesTests
{
    // Friday 13 November 2026, 12:00 here
    private readonly ExpressionCalculator _calculator =
        new(new FixedClock(new DateTimeOffset(2026, 11, 13, 12, 0, 0, TimeSpan.Zero), "UTC"));

    private string Text(string expression) => _calculator.Calculate(expression).Text;

    [Theory]
    [InlineData("1,000", "1000")]
    [InlineData("3,332,000.00 + 1", "3332001")]
    [InlineData("$3,332,000.00", "3332000")]
    [InlineData("$ 45.10 * 2", "90.2")]
    [InlineData("-$5", "-5")]
    [InlineData("($1,000)", "1000")]
    [InlineData("1e3", "1000")]
    [InlineData("2.5E-2", "0.025")]
    [InlineData("1e+2 + 1", "101")]
    [InlineData("0xFF", "255")]
    [InlineData("0Xff + 1", "256")]
    [InlineData("0b101", "5")]
    [InlineData("1,000 km to m", "1000000 m")]
    public void Numbers_AsTheyArePasted(string expression, string expected) =>
        Assert.Equal(expected, Text(expression));

    [Theory]
    [InlineData("max(1,000, 2)", "1000")]
    [InlineData("max(1,2)", "2")]
    [InlineData("max(1, 234)", "234")]
    [InlineData("max(1,234)", "1234")]
    [InlineData("max(1,000,2)", "1000")]
    [InlineData("max(1234,567)", "1234")]
    [InlineData("round(3.14159,2)", "3.14")]
    [InlineData("max(1.5,000)", "1.5")]
    [InlineData("min(0,100)", "0")]
    [InlineData("min(05,100)", "5")]
    public void Commas_GroupThousands_OnlyWithGroupsOfThree(string expression, string expected) =>
        Assert.Equal(expected, Text(expression));

    [Theory]
    [InlineData("1 $ 2", "Invalid character '$'", 2)]
    [InlineData("$", "Invalid character '$'", 0)]
    [InlineData("0x", "Expected 'to' after 'x'", 1)]
    [InlineData("1e", "Expected 'to' after 'e'", 1)]
    [InlineData("0x1FFFFFFFFFFFFFFFFFFFFFFFFF", "Number is too large '0x1FFFFFFFFFFFFFFFFFFFFFFFFF'", 0)]
    public void Numbers_ThatArentNumbers_SayWhy(string expression, string message, int position)
    {
        var error = Assert.Throws<ExpressionException>(() => Text(expression));

        Assert.Equal((message, position), (error.Message.Split(" at position")[0], error.Position));
    }

    [Theory]
    [InlineData("200 + 16%", "232")]
    [InlineData("200 - 15%", "170")]
    [InlineData("15% of 200", "30")]
    [InlineData("200 + 15% of 50", "207.5")]
    [InlineData("16%", "0.16")]
    [InlineData("200 * 16%", "32")]
    [InlineData("50 / 25%", "200")]
    [InlineData("$1,000 + 16%", "1160")]
    [InlineData("(200 + 16%) * 2", "464")]
    [InlineData("200 + 16 % - 2", "230")]
    [InlineData("7 % 3", "1")]
    [InlineData("-7 % 3", "-1")]
    [InlineData("10 % (4)", "2")]
    [InlineData("30 is what % of 120", "25%")]
    [InlineData("1 is what % of 3", "33.33333333333333333333333333%")]
    [InlineData("200 + -10%", "180")]
    [InlineData("200 - -10%", "220")]
    [InlineData("200 - +10%", "180")]
    public void Percentages_AndTheRemainderStill(string expression, string expected) =>
        Assert.Equal(expected, Text(expression));

    [Fact]
    public void Percentages_KeptInAName_AreTheirNumber()
    {
        var result = _calculator.Calculate("rate = 30 is what % of 120");

        Assert.Equal(("25%", "rate", 25m), (result.Text, result.AssignedName, result.Value!.Number));
    }

    [Theory]
    [InlineData("30 is what %", "Expected 'of' after 'what %'", 12)]
    [InlineData("30 is 5", "Write it as 30 is what % of 120", 3)]
    [InlineData("30 is what % of 0", "Division by zero", 3)]
    public void Percentages_ThatCantBeCalculated_SayWhy(string expression, string message, int position)
    {
        var error = Assert.Throws<ExpressionException>(() => Text(expression));

        Assert.Equal((message, position), (error.Message.Split(" at position")[0], error.Position));
    }

    [Theory]
    [InlineData("17:30 - 9:15", "8 h 15 min (8:15)")]
    [InlineData("1:30 + 2:45", "4 h 15 min (4:15)")]
    [InlineData("9:15 - 17:30", "-8 h 15 min (-8:15)")]
    [InlineData("5 pm - 9 am", "8 h (8:00)")]
    [InlineData("17:30", "17:30")]
    [InlineData("9:15 + 8 h", "17:15")]
    [InlineData("8 h + 9:15", "17:15")]
    [InlineData("22:00 + 3 h", "1:00, next day")]
    [InlineData("1:00 - 2 h", "23:00, previous day")]
    [InlineData("9:00 + 2 d", "9:00, 2 days later")]
    [InlineData("now", "12:00")]
    [InlineData("now + 90 min", "13:30")]
    [InlineData("now - 30 s", "11:59:30")]
    [InlineData("2 h + 30 min", "2 h 30 min (2:30)")]
    [InlineData("90 min", "1 h 30 min (1:30)")]
    [InlineData("45 s", "45 s (0:00:45)")]
    [InlineData("2 * 1:30", "3 h (3:00)")]
    [InlineData("(17:30 - 9:15) / 2", "4 h 7 min 30 s (4:07:30)")]
    [InlineData("1 d + 2 h", "1 day, 2 h")]
    [InlineData("2 d - 3 h", "1 day, 21 h")]
    [InlineData("1 d + 30 h", "2 days, 6 h")]
    [InlineData("1 d - 30 h", "-6 h (-6:00)")]
    [InlineData("-1 d - 2 h", "-1 day, -2 h")]
    [InlineData("36 h", "36 h (36:00)")]
    [InlineData("1 mo + 1 d - 1 h", "1 month, 23 h")]
    [InlineData("1.5 s", "1.5 s")]
    public void Times_AndLengthsOfADay_AddUp(string expression, string expected) =>
        Assert.Equal(expected, Text(expression));

    [Theory]
    [InlineData("2 h + 30 min to min", "150 min")]
    [InlineData("(17:30 - 9:15) to min", "495 min")]
    [InlineData("1 d + 12 h to h", "36 h")]
    [InlineData("3 h to min", "180 min")]
    [InlineData("5 * 2 h to min", "600 min")]
    [InlineData("(2 + 30) min to s", "1920 s")]
    public void LengthsOfTime_ConvertWithOrWithoutAUnitBeforeTo(string expression, string expected) =>
        Assert.Equal(expected, Text(expression));

    [Theory]
    [InlineData("10:00 Mexico to India", "21:30 India (UTC+5:30)")]
    [InlineData("now to UTC", "12:00 UTC")]
    public void TimeConversions_StayAsTheyWere(string expression, string expected) =>
        Assert.StartsWith(expected, Text(expression));

    [Theory]
    [InlineData("today + 2 h", "A date moves by whole days and whole months", 6)]
    [InlineData("9:00 + 1 mo", "A time moves by days, hours, minutes and seconds, not months", 5)]
    [InlineData("9:00 + 5", "Can't add a time and a number", 5)]
    [InlineData("-9:00", "A time can't be negative", 0)]
    [InlineData("sqrt(9:00)", "Expected a number, not a time", 5)]
    [InlineData("2 h + 1 mo to h", "A month has no fixed length: convert days, hours or minutes", 11)]
    [InlineData("2 h + 30 min to km", "Can't convert a length of time to km", 16)]
    [InlineData("10 to mi", "Expected a unit before 'to'", 3)]
    public void Times_ThatCantBeCalculated_SayWhy(string expression, string message, int position)
    {
        var error = Assert.Throws<ExpressionException>(() => Text(expression));

        Assert.Equal((message, position), (error.Message.Split(" at position")[0], error.Position));
    }

    [Theory]
    [InlineData("workdays(2026-11-13, 2026-11-13)", "1")]
    [InlineData("workdays(2026-11-14, 2026-11-15)", "0")]
    [InlineData("workdays(2026-11-09, 2026-11-15)", "5")]
    [InlineData("workdays(2026-11-13, 2026-11-16)", "2")]
    [InlineData("workdays(today, 2026-12-25)", "31")]
    [InlineData("workdays(2026-12-25, today)", "-31")]
    [InlineData("workdays(2026-01-01, 2026-12-31)", "261")]
    public void Workdays_CountMondaysToFridays_BothDatesIncluded(string expression, string expected) =>
        Assert.Equal(expected, Text(expression));

    // As the user guide shows them, with thousands grouped as the calculator window does
    [Theory]
    [InlineData("1,000 + 1", "1,001")]
    [InlineData("$3,332,000.00 / 12", "277,666.66666666666666666666667")]
    [InlineData("max(1,000, 2)", "1,000")]
    [InlineData("1e3", "1,000")]
    [InlineData("2:00 + 24 h - 22:00", "4 h (4:00)")]
    [InlineData("2:00 - 22:00", "-20 h (-20:00)")]
    [InlineData("(2 + 30) min to s", "1,920 s")]
    public void TheGuidesExamples(string expression, string expected) =>
        Assert.Equal(expected, _calculator.Calculate(expression, groupThousands: true).Text);

    [Fact]
    public void Workdays_OfSomethingElse_SaysWhy()
    {
        var error = Assert.Throws<ExpressionException>(() => Text("workdays(5, today)"));

        Assert.Equal(
            ("Expected a date, as 2026-12-25 or today", 9),
            (error.Message.Split(" at position")[0], error.Position));
    }
}
