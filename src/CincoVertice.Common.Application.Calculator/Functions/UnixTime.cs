using System.Globalization;

namespace CincoVertice.Common.Application.Calculator.Functions;

/// <summary>
///     Unix time, as logs write it: seconds since 1970-01-01 00:00 UTC, or milliseconds for a number of 13 digits or
///     more. To a date and time and back.
/// </summary>
public static class UnixTime
{
    // From here on a number is milliseconds: as seconds, it would be in the year 5138
    private const decimal MillisecondsFrom = 100_000_000_000m;

    /// <returns>
    ///     The time in UTC and in the local time zone: 2023-11-14 22:13:20 UTC, 2023-11-14 16:13:20 local (Tuesday);
    ///     with its milliseconds when it has some, and saying when the number was read as milliseconds.
    /// </returns>
    /// <exception cref="ArithmeticException">It's too far from 1970 to be a date.</exception>
    public static string Describe(decimal value, TimeZoneInfo local)
    {
        bool isMilliseconds = Math.Abs(value) >= MillisecondsFrom;
        DateTimeOffset utc;

        try
        {
            decimal ticks = value * (isMilliseconds ? TimeSpan.TicksPerMillisecond : TimeSpan.TicksPerSecond);
            utc = DateTimeOffset.UnixEpoch.AddTicks((long)Math.Round(ticks));
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or OverflowException)
        {
            throw new ArithmeticException("That's too far from 1970 to be a date");
        }

        string format = utc.Ticks % TimeSpan.TicksPerSecond == 0 ? "yyyy-MM-dd HH:mm:ss" : "yyyy-MM-dd HH:mm:ss.fff";
        DateTimeOffset there = TimeZoneInfo.ConvertTime(utc, local);

        return $"{utc.ToString(format, CultureInfo.InvariantCulture)} UTC, "
            + $"{there.ToString(format, CultureInfo.InvariantCulture)} local ({there.DayOfWeek})"
            + (isMilliseconds ? ", read as milliseconds" : string.Empty);
    }

    /// <returns>The seconds since 1970 of a time, with a fraction for its milliseconds.</returns>
    public static decimal SecondsOf(DateTimeOffset time) =>
        (decimal)(time - DateTimeOffset.UnixEpoch).Ticks / TimeSpan.TicksPerSecond;

    /// <returns>The seconds of midnight UTC that day began with.</returns>
    public static decimal SecondsOf(DateOnly date) =>
        SecondsOf(new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));

    /// <returns>
    ///     The seconds since 1970 of a date and time written as text: 2023-11-14 22:13:20, 2023-11-14T22:13:20Z, with
    ///     an offset such as -06:00 when it has one, in UTC when it hasn't.
    /// </returns>
    /// <exception cref="ArithmeticException">It isn't a date and time.</exception>
    public static decimal SecondsOf(string text)
    {
        if (!DateTimeOffset.TryParse(
            text.Trim(),
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal,
            out DateTimeOffset time))
        {
            throw new ArithmeticException($"'{text}' isn't a date and time, such as 2023-11-14 22:13:20");
        }

        return SecondsOf(time);
    }
}
