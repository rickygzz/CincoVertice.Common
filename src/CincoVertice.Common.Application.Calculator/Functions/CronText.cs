using System.Globalization;

namespace CincoVertice.Common.Application.Calculator.Functions;

/// <summary>
///     A cron expression in words, with the next times it runs: "Every 5 minutes, on Monday through Friday. Next: Fri
///     2026-11-27 09:00, 09:05, 09:10 (local time)".
/// </summary>
public static class CronText
{
    private const int NextCount = 3;

    // Before a list of times gets too long to read; a longer one is described by its fields
    private const int MaxTimesListed = 8;

    private static readonly string[] _monthNames = CultureInfo.InvariantCulture.DateTimeFormat.MonthNames;
    private static readonly string[] _dayNames = CultureInfo.InvariantCulture.DateTimeFormat.DayNames;

    /// <summary>What it does, then the next times it runs: in UTC for Azure Functions, else in local time.</summary>
    /// <param name="schedule">The schedule.</param>
    /// <param name="now">The time now.</param>
    /// <param name="local">The local time zone, for Unix's cron.</param>
    public static string Explain(CronSchedule schedule, DateTimeOffset now, TimeZoneInfo local)
    {
        if (schedule.IsAtStartup)
        {
            return "When the computer starts";
        }

        string text = Describe(schedule);
        DateTime from = schedule.HasSeconds ? now.UtcDateTime : TimeZoneInfo.ConvertTime(now, local).DateTime;
        List<DateTime> next = [.. schedule.RunsAfter(from).Take(NextCount)];

        return next.Count == 0
            ? $"{text}. It never runs: no date matches"
            : $"{text}. Next: {Times(next, schedule.HasSeconds)} ({(schedule.HasSeconds ? "UTC" : "local time")})";
    }

    /// <returns>What it does, as "Every 5 minutes, on Monday through Friday".</returns>
    public static string Describe(CronSchedule schedule)
    {
        string[] parts = [TimeOfDay(schedule), Days(schedule), Months(schedule.Month)];

        return string.Join(", ", parts.Where(part => part.Length > 0));
    }

    private static string TimeOfDay(CronSchedule schedule)
    {
        CronField second = schedule.Second;
        CronField minute = schedule.Minute;
        CronField hour = schedule.Hour;

        if (second.IsSingle(out int at) && at == 0)
        {
            return MinutesAndHours(minute, hour);
        }

        if (minute.IsAny && hour.IsAny)
        {
            if (second.IsAny)
            {
                return "Every second";
            }

            if (second.IsEvery(out int step))
            {
                return $"Every {step} seconds";
            }
        }

        if (second.IsSingle(out at) && minute.IsSingle(out int m) && hour.IsSingle(out int h))
        {
            return $"At {h:00}:{m:00}:{at:00}";
        }

        return $"At {Phrase(second, "second", null)}, {LowerFirst(MinutesAndHours(minute, hour))}";
    }

    private static string MinutesAndHours(CronField minute, CronField hour)
    {
        if (minute.IsAny && hour.IsAny)
        {
            return "Every minute";
        }

        if (minute.IsEvery(out int minutes) && hour.IsAny)
        {
            return $"Every {minutes} minutes";
        }

        if (minute.IsSingle(out int m))
        {
            if (hour.IsAny)
            {
                return $"Every hour at :{m:00}";
            }

            if (hour.IsSingle(out int h))
            {
                return $"At {h:00}:{m:00}";
            }

            if (hour.IsEvery(out int hours))
            {
                return $"Every {hours} hours at :{m:00}";
            }

            if (hour.IsList && hour.Values.Count <= MaxTimesListed)
            {
                return $"At {List(hour.Values.Select(value => $"{value:00}:{m:00}"))}";
            }

            if (hour.IsRange(out int from, out int to))
            {
                return $"Every hour from {from:00}:{m:00} to {to:00}:{m:00}";
            }
        }

        if (minute.IsList && hour.IsSingle(out int single) && minute.Values.Count <= MaxTimesListed)
        {
            return $"At {List(minute.Values.Select(value => $"{single:00}:{value:00}"))}";
        }

        string? span = hour.IsSingle(out single) ? $"from {single:00}:00 to {single:00}:59"
            : hour.IsRange(out int first, out int last) ? $"from {first:00}:00 to {last:00}:59"
            : null;

        if (span is not null)
        {
            if (minute.IsAny)
            {
                return $"Every minute {span}";
            }

            if (minute.IsEvery(out minutes))
            {
                return $"Every {minutes} minutes {span}";
            }
        }

        return $"At {Phrase(minute, "minute", null)} past {Phrase(hour, "hour", null)}";
    }

    // Unix's cron runs on a day that matches either when both are given; Azure Functions' on one that matches both
    private static string Days(CronSchedule schedule)
    {
        string day = schedule.Day.IsAny
            ? string.Empty
            : schedule.Day.IsEvery(out int step)
                ? $"on every {Ordinal(step)} day of the month"
                : $"on {Phrase(schedule.Day, "day", null)} of the month";
        string weekday = schedule.Weekday.IsAny
            ? string.Empty
            : Phrase(schedule.Weekday, "day of the week", value => _dayNames[value % 7]);

        if (day.Length == 0 && weekday.Length == 0)
        {
            return string.Empty;
        }

        if (weekday.Length == 0)
        {
            return day;
        }

        if (day.Length == 0)
        {
            return $"on {weekday}";
        }

        return schedule.HasSeconds ? $"{day}, if it's {weekday}" : $"{day} or on {weekday}";
    }

    private static string Months(CronField month)
    {
        if (month.IsAny)
        {
            return string.Empty;
        }

        return month.IsEvery(out int step)
            ? $"every {Ordinal(step)} month"
            : $"in {Phrase(month, "month", value => _monthNames[value - 1])}";
    }

    /// <summary>
    ///     A field's values in words: "minute 5", "minutes 0 and 30", "minutes 10 through 20", "every 15th minute";
    ///     with names, "Monday through Friday".
    /// </summary>
    private static string Phrase(CronField field, string unit, Func<int, string>? name)
    {
        if (field.IsAny)
        {
            return $"every {unit}";
        }

        if (field.IsEvery(out int every))
        {
            return $"every {Ordinal(every)} {unit}";
        }

        Func<int, string> write = name ?? (value => value.ToString(CultureInfo.InvariantCulture));
        IEnumerable<string> parts = field.Parts.Select(part =>
            part.Step > 1
                ? $"every {Ordinal(part.Step)} from {write(part.From)} through {write(part.To)}"
                : part.From == part.To
                    ? write(part.From)
                    : $"{write(part.From)} through {write(part.To)}");
        string list = List(parts);

        return name is not null ? list : $"{unit}{(field.Values.Count > 1 ? "s" : string.Empty)} {list}";
    }

    // The first in full, then only the time while the date is the same
    private static string Times(IReadOnlyList<DateTime> times, bool hasSeconds)
    {
        string time = hasSeconds ? "HH:mm:ss" : "HH:mm";
        List<string> written = [];

        for (int i = 0; i < times.Count; i++)
        {
            string format = i > 0 && times[i].Date == times[i - 1].Date ? time : $"ddd yyyy-MM-dd {time}";
            written.Add(times[i].ToString(format, CultureInfo.InvariantCulture));
        }

        return string.Join(", ", written);
    }

    private static string List(IEnumerable<string> items)
    {
        List<string> all = [.. items];

        return all.Count <= 1 ? string.Concat(all) : $"{string.Join(", ", all[..^1])} and {all[^1]}";
    }

    private static string Ordinal(int n)
    {
        string suffix = (n % 100) is 11 or 12 or 13
            ? "th"
            : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };

        return $"{n}{suffix}";
    }

    private static string LowerFirst(string text) =>
        text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text[1..];
}
