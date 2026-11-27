using System.Globalization;

namespace CincoVertice.Common.Application.Scripting;

/// <summary>
///     Script values are decimal (number), string (text), bool, <see cref="IReadOnlyList{T}"/> of values (list) and
///     <see cref="IReadOnlyDictionary{TKey, TValue}"/> of names and values (map), plus <see cref="Nothing"/> for the
///     result of a function that returns no value, such as say().
/// </summary>
public static class ScriptValue
{
    /// <summary>The result of a function that returns no value. It can't be stored or used in an expression.</summary>
    public static readonly object Nothing = new();

    /// <summary>
    ///     The value as text: numbers without trailing zeros and with a . as decimal point, true or false, and lists
    ///     as [a, 1, true].
    /// </summary>
    public static string ToText(object value) => value switch
    {
        string text => text,
        decimal number => number.ToString("0.############################", CultureInfo.InvariantCulture),
        bool flag => flag ? "true" : "false",
        IReadOnlyList<object> list => "[" + string.Join(", ", list.Select(ToText)) + "]",
        IReadOnlyDictionary<string, object> map =>
            "{" + string.Join(", ", map.Select(pair => $"{pair.Key}: {ToText(pair.Value)}")) + "}",
        _ => string.Empty
    };

    /// <summary>
    ///     A map of these names and values, in this order; names are matched ignoring case, as variables are. Maps,
    ///     as lists, are never changed: map.set and the like give a new one.
    /// </summary>
    public static IReadOnlyDictionary<string, object> Map(IEnumerable<KeyValuePair<string, object>> pairs)
    {
        var map = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        foreach (var (name, value) in pairs)
        {
            map[name] = value;
        }

        return map.AsReadOnly();
    }

    /// <summary>The value's type for error messages: "a number", "a text", "true or false", "a list", "a map".</summary>
    public static string Describe(object value) => value switch
    {
        string => "a text",
        decimal => "a number",
        bool => "true or false",
        IReadOnlyList<object> => "a list",
        IReadOnlyDictionary<string, object> => "a map",
        _ => "no value"
    };

    /// <summary>
    ///     Whether two values are equal: same type and value, lists item by item, maps name by name. Texts are
    ///     case-sensitive, and a text never equals a number.
    /// </summary>
    public static bool AreEqual(object left, object right)
    {
        if (left is IReadOnlyList<object> leftList && right is IReadOnlyList<object> rightList)
        {
            return leftList.Count == rightList.Count
                && leftList.Zip(rightList).All(pair => AreEqual(pair.First, pair.Second));
        }

        // The same names with equal values, in any order
        if (left is IReadOnlyDictionary<string, object> leftMap && right is IReadOnlyDictionary<string, object> rightMap)
        {
            return leftMap.Count == rightMap.Count
                && leftMap.All(pair => rightMap.TryGetValue(pair.Key, out object? value) && AreEqual(pair.Value, value));
        }

        return Equals(left, right);
    }
}
