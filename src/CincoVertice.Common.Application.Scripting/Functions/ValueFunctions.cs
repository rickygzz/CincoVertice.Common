using System.Text.RegularExpressions;

namespace CincoVertice.Common.Application.Scripting.Functions;

/// <summary>
///     The functions that work on values alone, without the desktop: more of text and list, and math and map. Positions
///     start at 1, as list items do, and 0 is "not found"; texts are compared ignoring case, as text.contains does.
/// </summary>
public static class ValueFunctions
{
    // Long enough for any pattern a script means; a pattern that takes longer is a mistake, as (a+)+b
    private static readonly TimeSpan _regexTime = TimeSpan.FromSeconds(1);

    // Any number of numbers, or a list of them
    private const int MaxNumbers = 100;

    // A rounding finer than decimal can keep is a mistake
    private const int MaxDigits = 15;

    public static IEnumerable<ScriptFunction> Create() =>
    [
        // split(text, separator): the parts as a list; "\n" splits at any line ending
        new("text.split", 2, 2, a => Value(Split(a))),
        new("text.join", 1, 2, a => Value(string.Join(a.Text(1, string.Empty), a.List(0).Select(ScriptValue.ToText)))),
        // substring(text, start, length): from position start, the first is 1; to the end without a length
        new("text.substring", 2, 3, a => Value(Substring(a))),
        new("text.indexof", 2, 2, a => Value(a.Text(0).IndexOf(a.Text(1), StringComparison.OrdinalIgnoreCase) + 1)),
        new("text.startswith", 2, 2, a => Value(a.Text(0).StartsWith(a.Text(1), StringComparison.OrdinalIgnoreCase))),
        new("text.endswith", 2, 2, a => Value(a.Text(0).EndsWith(a.Text(1), StringComparison.OrdinalIgnoreCase))),
        // match(text, pattern): [the match, then each group], or [] when there's none
        new("text.match", 2, 2, a => Value(Match(a))),
        // regexreplace(text, pattern, replacement): every match replaced; $1 in the replacement is the first group
        new("text.regexreplace", 3, 3, a => Value(InTime(a, () => Regex(a).Replace(a.Text(0), a.Text(2))))),

        // round(x), round(x, digits): halves away from zero, as at school: round(2.5) is 3
        new("math.round", 1, 2, a => Value(Math.Round(
            a.Number(0),
            a.Count > 1 ? (int)Whole(a, 1, "the digits", 0, MaxDigits) : 0,
            MidpointRounding.AwayFromZero))),
        new("math.floor", 1, 1, a => Value(Math.Floor(a.Number(0)))),
        new("math.ceiling", 1, 1, a => Value(Math.Ceiling(a.Number(0)))),
        new("math.abs", 1, 1, a => Value(Math.Abs(a.Number(0)))),
        // min(a, b, ...) or min(list)
        new("math.min", 1, MaxNumbers, a => Value(Numbers(a).Min())),
        new("math.max", 1, MaxNumbers, a => Value(Numbers(a).Max())),
        // random(from, to): a whole number from one to the other, both included
        new("math.random", 2, 2, a => Value(Random(a))),

        // sort(list): numbers from the smallest, or texts in alphabetical order, ignoring case
        new("list.sort", 1, 1, a => Value(Sort(a))),
        new("list.reverse", 1, 1, a => Value(Items(a.List(0).Reverse()))),
        // slice(list, start, count): the items from position start; to the end without a count
        new("list.slice", 2, 3, a => Value(Slice(a))),
        new("list.indexof", 2, 2, a => Value(IndexOf(a.List(0), a.Value(1)))),

        // map: {"name": value, ...}; never changed, so set and remove give a new map
        new("map.keys", 1, 1, a => Value(Items(a.Map(0).Keys))),
        new("map.values", 1, 1, a => Value(Items(a.Map(0).Values))),
        new("map.length", 1, 1, a => Value(a.Map(0).Count)),
        new("map.has", 2, 2, a => Value(a.Map(0).ContainsKey(Name(a)))),
        // get(m, name, value): its value, or the value given when it has no such name
        new("map.get", 3, 3, a => Value(a.Map(0).TryGetValue(Name(a), out object? found) ? found : a.Value(2))),
        new("map.set", 3, 3, a => Value(ScriptValue.Map([.. a.Map(0), KeyValuePair.Create(Name(a), a.Value(2))]))),
        new("map.remove", 2, 2, a =>
        {
            string name = Name(a);

            return Value(ScriptValue.Map(
                a.Map(0).Where(pair => !pair.Key.Equals(name, StringComparison.OrdinalIgnoreCase))));
        }),
    ];

    private static Task<object> Value(object value) => Task.FromResult(value);

    private static Task<object> Value(int value) => Task.FromResult<object>((decimal)value);

    private static IReadOnlyList<object> Items(IEnumerable<object> items) => items.ToList().AsReadOnly();

    private static IReadOnlyList<object> Items(IEnumerable<string> items) => items.Cast<object>().ToList().AsReadOnly();

    private static decimal Whole(ScriptArguments a, int index, string what, decimal min, decimal max)
    {
        decimal value = a.Number(index);

        if (value < min || value > max || value != decimal.Truncate(value))
        {
            throw a.Error($"{what} must be a whole number from {min} to {max}, not {ScriptValue.ToText(value)}");
        }

        return value;
    }

    private static IReadOnlyList<object> Split(ScriptArguments a)
    {
        string separator = a.Text(1);

        if (separator.Length == 0)
        {
            throw a.Error("the separator can't be empty");
        }

        // Lines with any ending, as a file read gives them
        string text = separator == "\n" ? a.Text(0).ReplaceLineEndings("\n") : a.Text(0);

        return Items(text.Split(separator));
    }

    private static string Substring(ScriptArguments a)
    {
        string text = a.Text(0);
        int start = (int)Whole(a, 1, "the start", 1, int.MaxValue) - 1;

        if (start >= text.Length)
        {
            return string.Empty;
        }

        int length = a.Count > 2 ? (int)Whole(a, 2, "the length", 0, int.MaxValue) : text.Length;

        return text.Substring(start, Math.Min(length, text.Length - start));
    }

    /// <summary>The pattern, read once per call, ignoring case as the other text functions do.</summary>
    private static Regex Regex(ScriptArguments a)
    {
        try
        {
            return new Regex(a.Text(1), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, _regexTime);
        }
        catch (ArgumentException ex)
        {
            throw a.Error($"the pattern isn't valid: {ex.Message}");
        }
    }

    private static IReadOnlyList<object> Match(ScriptArguments a)
    {
        Match match = InTime(a, () => Regex(a).Match(a.Text(0)));

        return match.Success ? Items(match.Groups.Cast<Group>().Select(group => group.Value)) : [];
    }

    /// <summary>A pattern's work, which gives up after <see cref="_regexTime"/>.</summary>
    private static T InTime<T>(ScriptArguments a, Func<T> work)
    {
        try
        {
            return work();
        }
        catch (RegexMatchTimeoutException)
        {
            throw a.Error($"the pattern takes more than {_regexTime.TotalSeconds} second; make it simpler");
        }
    }

    private static List<decimal> Numbers(ScriptArguments a)
    {
        IReadOnlyList<object> values = a.Count == 1 && a.Value(0) is IReadOnlyList<object> list
            ? list
            : [.. Enumerable.Range(0, a.Count).Select(a.Value)];

        if (values.Count == 0)
        {
            throw a.Error("the list is empty");
        }

        return [.. values.Select(value => value as decimal? ?? throw a.Error(
            $"give numbers, or a list of numbers, not {ScriptValue.Describe(value)}"))];
    }

    private static decimal Random(ScriptArguments a)
    {
        decimal from = Whole(a, 0, "from", int.MinValue, int.MaxValue - 1);
        decimal to = Whole(a, 1, "to", int.MinValue, int.MaxValue - 1);

        if (to < from)
        {
            throw a.Error($"to ({ScriptValue.ToText(to)}) is less than from ({ScriptValue.ToText(from)})");
        }

        return System.Random.Shared.NextInt64((long)from, (long)to + 1);
    }

    private static IReadOnlyList<object> Sort(ScriptArguments a)
    {
        IReadOnlyList<object> list = a.List(0);

        if (list.All(item => item is decimal))
        {
            return Items(list.OrderBy(item => (decimal)item));
        }

        if (list.All(item => item is string))
        {
            return Items(list
                .Cast<string>()
                .Order(StringComparer.OrdinalIgnoreCase)
                .ThenBy(text => text, StringComparer.Ordinal));
        }

        throw a.Error("sorts a list of numbers or a list of texts, not of both or of other values");
    }

    private static IReadOnlyList<object> Slice(ScriptArguments a)
    {
        IReadOnlyList<object> list = a.List(0);
        int start = (int)Whole(a, 1, "the start", 1, int.MaxValue) - 1;
        int count = a.Count > 2 ? (int)Whole(a, 2, "the count", 0, int.MaxValue) : list.Count;

        return Items(list.Skip(start).Take(count));
    }

    private static int IndexOf(IReadOnlyList<object> list, object item)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (ScriptValue.AreEqual(list[i], item))
            {
                return i + 1;
            }
        }

        return 0;
    }

    // A map's name: a text, as in {"name": value}
    private static string Name(ScriptArguments a) =>
        a.Value(1) as string ?? throw a.Error($"a map's names are texts, not {ScriptValue.Describe(a.Value(1))}");
}
