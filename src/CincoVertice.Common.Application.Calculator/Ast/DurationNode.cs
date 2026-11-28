using System.Globalization;

namespace CincoVertice.Common.Application.Calculator.Ast;

/// <summary>A length of time: 30 d, 2 wk, 3 months, 1 yr, and of a day, 2 h, 90 min, 30 s.</summary>
/// <param name="Months">Its months, years being 12.</param>
/// <param name="Days">Its days, weeks being 7.</param>
/// <param name="Position">Where its number is.</param>
/// <param name="Seconds">Its hours, minutes and seconds, in seconds.</param>
public record DurationNode(decimal Months, decimal Days, int Position, decimal Seconds = 0) : ExpressionNode(Position)
{
    public override string ToString() =>
        $"({Months.ToString(CultureInfo.InvariantCulture)} months {Days.ToString(CultureInfo.InvariantCulture)} days"
        + (Seconds == 0 ? ")" : $" {Seconds.ToString(CultureInfo.InvariantCulture)} s)");
}
