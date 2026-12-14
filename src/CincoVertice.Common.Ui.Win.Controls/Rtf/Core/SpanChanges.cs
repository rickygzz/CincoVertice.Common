namespace CincoVertice.Common.Ui.Win.Controls.Rtf.Core;

/// <summary>
///     Which spans of a text changed since the ones given last, so only they are colored again: coloring takes a while
///     per span, and typing usually changes one or two.
/// </summary>
public static class SpanChanges
{
    /// <param name="before">The spans given last.</param>
    /// <param name="now">The spans given now, in the same order.</param>
    /// <param name="moved">One of those given last, moved by the edit: its start plus how much the text grew.</param>
    /// <returns>
    ///     How many spans are the same at the start, and how many at the end once moved; never more than either list has
    ///     between them.
    /// </returns>
    public static (int Prefix, int Suffix) Of<T>(IReadOnlyList<T> before, IReadOnlyList<T> now, Func<T, T> moved)
    {
        EqualityComparer<T> same = EqualityComparer<T>.Default;
        int maxSame = Math.Min(before.Count, now.Count);
        int prefix = 0;

        while (prefix < maxSame && same.Equals(before[prefix], now[prefix]))
        {
            prefix++;
        }

        int suffix = 0;

        while (suffix < maxSame - prefix
            && same.Equals(moved(before[before.Count - suffix - 1]), now[now.Count - suffix - 1]))
        {
            suffix++;
        }

        return (prefix, suffix);
    }
}
