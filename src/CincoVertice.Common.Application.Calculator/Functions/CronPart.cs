namespace CincoVertice.Common.Application.Calculator.Functions;

/// <summary>
///     One of a cron field's parts, between its commas: * (any), 5, 1-5, */15, 10-30/5 or 10/5.
/// </summary>
/// <param name="From">The first value.</param>
/// <param name="To">The last value; From for a single one.</param>
/// <param name="Step">Every how many; 1 for each.</param>
/// <param name="IsAny">Written as * or ?: the field's whole range.</param>
public sealed record CronPart(int From, int To, int Step, bool IsAny)
{
    public IEnumerable<int> Values()
    {
        for (int value = From; value <= To; value += Step)
        {
            yield return value;
        }
    }
}
