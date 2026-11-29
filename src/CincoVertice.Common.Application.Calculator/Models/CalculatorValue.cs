using System.Globalization;

namespace CincoVertice.Common.Application.Calculator.Models;

/// <summary>
///     What a calculation gives, and what a name keeps: a number, a date, a length of time, a time of day, or a text. A
///     length has months apart from days, since a month has no fixed number of days (2026-01-31 + 1 month is
///     2026-02-28), and its hours, minutes and seconds apart from both, since a date moves by whole days.
/// </summary>
public sealed record CalculatorValue
{
    private const decimal SecondsPerDay = 86400;

    private CalculatorValue(
        CalculatorValueKind kind,
        decimal number,
        DateOnly date,
        decimal months,
        decimal days,
        string text = "",
        decimal seconds = 0)
    {
        Text = text;
        Kind = kind;
        Number = number;
        Date = date;
        Months = months;
        Days = days;
        Seconds = seconds;
    }

    public CalculatorValueKind Kind { get; }

    /// <summary>The number; 0 for the others.</summary>
    public decimal Number { get; }

    /// <summary>The date; <see cref="DateOnly.MinValue"/> for the others.</summary>
    public DateOnly Date { get; }

    /// <summary>A length of time's months, years being 12; 0 for the others.</summary>
    public decimal Months { get; }

    /// <summary>A length of time's days, weeks being 7; 0 for the others.</summary>
    public decimal Days { get; }

    /// <summary>
    ///     A length of time's hours, minutes and seconds, in seconds; a time of day's seconds since midnight, more than
    ///     a day's or below 0 once moved to another day. 0 for the others.
    /// </summary>
    public decimal Seconds { get; }

    /// <summary>The text; empty for the others.</summary>
    public string Text { get; }

    public static CalculatorValue FromNumber(decimal number) =>
        new(CalculatorValueKind.Number, number, DateOnly.MinValue, 0, 0);

    public static CalculatorValue FromDate(DateOnly date) => new(CalculatorValueKind.Date, 0, date, 0, 0);

    public static CalculatorValue FromText(string text) =>
        new(CalculatorValueKind.Text, 0, DateOnly.MinValue, 0, 0, text);

    public static CalculatorValue FromDuration(decimal months, decimal days, decimal seconds = 0) =>
        new(CalculatorValueKind.Duration, 0, DateOnly.MinValue, months, days, seconds: seconds);

    /// <param name="seconds">Since midnight of the day it's on.</param>
    public static CalculatorValue FromTime(decimal seconds) =>
        new(CalculatorValueKind.Time, 0, DateOnly.MinValue, 0, 0, seconds: seconds);

    /// <summary>
    ///     As the calculator shows it: a number as <see cref="ExpressionCalculator.Format"/> writes it, a date with its
    ///     day of the week (2026-12-25 (Friday)), a length of time in months, days, hours and minutes (1 month, 3 days;
    ///     8 h 15 min (8:15)), a time of day as a clock shows it (17:30, next day).
    /// </summary>
    /// <param name="groupThousands">Separate a number's thousands with ','.</param>
    public string ToText(bool groupThousands = false) => Kind switch
    {
        CalculatorValueKind.Date =>
            $"{Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} ({Date.DayOfWeek})",
        CalculatorValueKind.Duration => DurationText(groupThousands),
        CalculatorValueKind.Time => TimeText(),
        CalculatorValueKind.Text => Text,
        _ => ExpressionCalculator.Format(Number, groupThousands),
    };

    private string DurationText(bool groupThousands)
    {
        List<string> parts = [];
        (decimal days, decimal total) = WholeDays();

        if (Months != 0)
        {
            parts.Add(Counted(Months, "month", groupThousands));
        }

        if (days != 0 || (parts.Count == 0 && total == 0))
        {
            parts.Add(Counted(days, "day", groupThousands));
        }

        if (total == 0)
        {
            return string.Join(", ", parts);
        }

        string sign = total < 0 ? "-" : string.Empty;
        (decimal hours, decimal minutes, decimal seconds) = Split(Math.Abs(total));
        List<string> time = [];

        if (hours != 0)
        {
            time.Add($"{ExpressionCalculator.Format(hours, groupThousands)} h");
        }

        if (minutes != 0)
        {
            time.Add($"{ExpressionCalculator.Format(minutes)} min");
        }

        if (seconds != 0)
        {
            time.Add($"{ExpressionCalculator.Format(seconds)} s");
        }

        parts.Add(sign + string.Join(" ", time));

        // As a clock writes it too, when it's only hours and minutes, or whole seconds: 8 h 15 min (8:15)
        bool isClockLike = parts.Count == 1 && seconds == decimal.Truncate(seconds);

        return isClockLike
            ? $"{parts[0]} ({sign}{Clock(hours, minutes, seconds)})"
            : string.Join(", ", parts);
    }

    /// <summary>
    ///     The days and seconds to write: whole days and seconds of opposite signs, or seconds of a day or more,
    ///     carried into each other, so 2 d - 3 h is 1 day, 21 h and 1 d + 30 h is 2 days, 6 h. Lengths of a day or more
    ///     made of hours alone stay hours: 36 h.
    /// </summary>
    private (decimal Days, decimal Seconds) WholeDays()
    {
        // Days too many to have their seconds counted in a decimal are written as they are
        if (Days == 0 || Seconds == 0 || Days != decimal.Truncate(Days) || Math.Abs(Days) > 1e20m)
        {
            return (Days, Seconds);
        }

        decimal all = (Days * SecondsPerDay) + Seconds;
        decimal days = decimal.Truncate(all / SecondsPerDay);

        return (days, all - (days * SecondsPerDay));
    }

    // 17:30, or 1:30, next day: the time on its day, and the day it moved to
    private string TimeText()
    {
        decimal dayOffset = Math.Floor(Seconds / SecondsPerDay);
        (decimal hours, decimal minutes, decimal seconds) = Split(Seconds - (dayOffset * SecondsPerDay));
        string clock = Clock(hours, minutes, decimal.Truncate(seconds));

        return dayOffset switch
        {
            0 => clock,
            1 => $"{clock}, next day",
            -1 => $"{clock}, previous day",
            > 0 => $"{clock}, {ExpressionCalculator.Format(dayOffset)} days later",
            _ => $"{clock}, {ExpressionCalculator.Format(-dayOffset)} days before",
        };
    }

    private static (decimal Hours, decimal Minutes, decimal Seconds) Split(decimal seconds)
    {
        decimal hours = decimal.Truncate(seconds / 3600);
        decimal minutes = decimal.Truncate((seconds - (hours * 3600)) / 60);

        return (hours, minutes, seconds - (hours * 3600) - (minutes * 60));
    }

    // 8:15, 8:15:30
    private static string Clock(decimal hours, decimal minutes, decimal seconds)
    {
        CultureInfo invariant = CultureInfo.InvariantCulture;
        string clock = $"{hours.ToString(invariant)}:{minutes.ToString("00", invariant)}";

        return seconds == 0 ? clock : $"{clock}:{seconds.ToString("00", CultureInfo.InvariantCulture)}";
    }

    private static string Counted(decimal count, string unit, bool groupThousands) =>
        $"{ExpressionCalculator.Format(count, groupThousands)} {unit}{(Math.Abs(count) == 1 ? string.Empty : "s")}";
}
