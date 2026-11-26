using System.Globalization;

namespace CincoVertice.Common.Application.Calculator.Functions;

/// <summary>
///     A cron expression: 5 fields, minute hour day month weekday, as Unix's cron reads them, in local time; or 6, the
///     second first, as Azure Functions' (NCRONTAB) does, in UTC. Fields take *, ?, numbers, ranges (1-5), steps (*/15,
///     10-30/5, 10/5), lists (1,15) and the names of months and weekdays (JAN, MON-FRI); 0 and 7 are Sunday. A line
///     may also be one of @yearly, @annually, @monthly, @weekly, @daily, @midnight, @hourly or @reboot.
/// </summary>
public sealed class CronSchedule
{
    // How far ahead the next times are looked for: 29 February comes back within 8 years
    private const int DaysAhead = 366 * 8;

    private static readonly string[] _months =
        ["JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC"];

    private static readonly string[] _weekdays = ["SUN", "MON", "TUE", "WED", "THU", "FRI", "SAT"];

    private static readonly Dictionary<string, string> _macros = new(StringComparer.OrdinalIgnoreCase)
    {
        ["@yearly"] = "0 0 1 1 *",
        ["@annually"] = "0 0 1 1 *",
        ["@monthly"] = "0 0 1 * *",
        ["@weekly"] = "0 0 * * 0",
        ["@daily"] = "0 0 * * *",
        ["@midnight"] = "0 0 * * *",
        ["@hourly"] = "0 * * * *",
    };

    private CronSchedule(bool hasSeconds, IReadOnlyList<CronField> fields)
    {
        HasSeconds = hasSeconds;
        Second = fields[0];
        Minute = fields[1];
        Hour = fields[2];
        Day = fields[3];
        Month = fields[4];
        Weekday = fields[5];
    }

    /// <summary>6 fields, as Azure Functions writes them: in UTC, and a day must match both day and weekday.</summary>
    public bool HasSeconds { get; }

    /// <summary>Always 0 in a schedule of 5 fields.</summary>
    public CronField Second { get; }

    public CronField Minute { get; }

    public CronField Hour { get; }

    public CronField Day { get; }

    public CronField Month { get; }

    public CronField Weekday { get; }

    /// <summary>@reboot: when the computer starts, not at a time.</summary>
    public bool IsAtStartup { get; private init; }

    /// <exception cref="ArithmeticException">It isn't a cron expression; the message says what's wrong.</exception>
    public static CronSchedule Parse(string text)
    {
        string line = text.Trim();

        if (line.Equals("@reboot", StringComparison.OrdinalIgnoreCase))
        {
            CronSchedule daily = Parse("0 0 * * *");

            return new CronSchedule(
                false,
                [daily.Second, daily.Minute, daily.Hour, daily.Day, daily.Month, daily.Weekday])
            {
                IsAtStartup = true,
            };
        }

        if (_macros.TryGetValue(line, out string? expanded))
        {
            line = expanded;
        }

        string[] fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        if (fields.Length is not (5 or 6))
        {
            throw new ArithmeticException(
                "A cron expression has 5 fields, minute hour day month weekday, or 6 for Azure Functions, the second "
                + $"first; this has {fields.Length}");
        }

        bool hasSeconds = fields.Length == 6;
        int first = hasSeconds ? 1 : 0;

        return new CronSchedule(
            hasSeconds,
            [
                ParseField(hasSeconds ? fields[0] : "0", "second", 0, 59, null),
                ParseField(fields[first], "minute", 0, 59, null),
                ParseField(fields[first + 1], "hour", 0, 23, null),
                ParseField(fields[first + 2], "day", 1, 31, null),
                ParseField(fields[first + 3], "month", 1, 12, _months),
                ParseField(fields[first + 4], "weekday", 0, 7, _weekdays),
            ]);
    }

    /// <summary>
    ///     Whether it runs that day. Unix's cron runs on a day that matches the day or the weekday when both are
    ///     given; Azure Functions' only on one that matches both.
    /// </summary>
    public bool RunsOn(DateTime date)
    {
        if (!Month.Allows(date.Month))
        {
            return false;
        }

        bool day = Day.Allows(date.Day);
        bool weekday = Weekday.Allows((int)date.DayOfWeek);

        return HasSeconds || Day.IsAny || Weekday.IsAny ? day && weekday : day || weekday;
    }

    /// <returns>The times it runs after a time, the next first, as far as 8 years ahead.</returns>
    public IEnumerable<DateTime> RunsAfter(DateTime after)
    {
        if (IsAtStartup)
        {
            yield break;
        }

        for (int i = 0; i <= DaysAhead; i++)
        {
            DateTime date = after.Date.AddDays(i);

            if (!RunsOn(date))
            {
                continue;
            }

            foreach (int hour in Hour.Values)
            {
                foreach (int minute in Minute.Values)
                {
                    foreach (int second in Second.Values)
                    {
                        DateTime time = date.AddHours(hour).AddMinutes(minute).AddSeconds(second);

                        if (time > after)
                        {
                            yield return time;
                        }
                    }
                }
            }
        }
    }

    private static CronField ParseField(string text, string name, int min, int max, string[]? names)
    {
        List<CronPart> parts = [.. text.Split(',').Select(piece => ParsePart(piece, name, min, max, names))];
        IEnumerable<int> values = parts.SelectMany(part => part.Values());

        // Sunday is 0 and 7 alike
        if (name == "weekday")
        {
            values = values.Select(value => value == 7 ? 0 : value);
        }

        return new CronField(name, parts, [.. values.Distinct().Order()]);
    }

    private static CronPart ParsePart(string piece, string name, int min, int max, string[]? names)
    {
        string[] stepped = piece.Split('/');

        if (piece.Length == 0 || stepped.Length > 2)
        {
            throw new ArithmeticException($"In the {name} field, '{piece}' isn't a value, a range or a step");
        }

        int step = 1;

        if (stepped.Length == 2 && (!int.TryParse(stepped[1], CultureInfo.InvariantCulture, out step) || step < 1))
        {
            throw new ArithmeticException($"In the {name} field, the step of '{piece}' isn't a whole number above 0");
        }

        string range = stepped[0];

        // The weekday's whole range is Sunday to Saturday once, not 0 to 7
        if (range is "*" or "?")
        {
            return new CronPart(min, name == "weekday" ? 6 : max, step, true);
        }

        string[] ends = range.Split('-');

        if (ends.Length > 2)
        {
            throw new ArithmeticException($"In the {name} field, '{piece}' isn't a value, a range or a step");
        }

        int from = Value(ends[0], name, min, max, names);

        // 10/5: from 10 to the end, every 5
        int to = ends.Length == 2 ? Value(ends[1], name, min, max, names) : stepped.Length == 2 ? max : from;

        if (to < from)
        {
            throw new ArithmeticException($"In the {name} field, '{piece}' goes backwards");
        }

        return new CronPart(from, to, step, false);
    }

    private static int Value(string text, string name, int min, int max, string[]? names)
    {
        int index = names is null
            ? -1
            : Array.FindIndex(names, known => known.Equals(text, StringComparison.OrdinalIgnoreCase));

        if (index >= 0)
        {
            return name == "month" ? index + 1 : index;
        }

        if (!int.TryParse(text, CultureInfo.InvariantCulture, out int value) || value < min || value > max)
        {
            throw new ArithmeticException($"In the {name} field, '{text}' isn't from {min} to {max}");
        }

        return value;
    }
}
