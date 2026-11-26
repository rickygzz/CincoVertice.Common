namespace CincoVertice.Common.Application.Calculator.Functions;

/// <summary>A field of a cron expression: the values it allows, and how it was written, to describe it.</summary>
/// <param name="Name">minute, hour...: what an error says.</param>
/// <param name="Parts">Its parts, between its commas.</param>
/// <param name="Values">Every value it allows, ascending; for the weekday, Sunday is 0, also when written 7.</param>
public sealed record CronField(string Name, IReadOnlyList<CronPart> Parts, IReadOnlyList<int> Values)
{
    /// <summary>Written as * or ?: no restriction.</summary>
    public bool IsAny => Parts is [{ IsAny: true, Step: 1 }];

    /// <summary>One value, as 5.</summary>
    public bool IsSingle(out int value)
    {
        value = Parts is [{ IsAny: false, Step: 1 } part] && part.From == part.To ? part.From : -1;

        return value >= 0;
    }

    /// <summary>Every so many over its whole range, as */15.</summary>
    public bool IsEvery(out int step)
    {
        step = Parts is [{ IsAny: true, Step: > 1 } part] ? part.Step : 0;

        return step > 0;
    }

    /// <summary>Only single values, as 9,12,15.</summary>
    public bool IsList => Parts.All(part => !part.IsAny && part.From == part.To);

    /// <summary>From one value to another, as 9-17.</summary>
    public bool IsRange(out int from, out int to)
    {
        (from, to) = Parts is [{ IsAny: false, Step: 1 } part] && part.From < part.To ? (part.From, part.To) : (-1, -1);

        return from >= 0;
    }

    public bool Allows(int value) => Values.Contains(value);
}
