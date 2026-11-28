using System.Globalization;

namespace CincoVertice.Common.Application.Calculator.Ast;

/// <summary>A time of day in a calculation, not followed by a place: 17:30, 5 pm.</summary>
/// <param name="Seconds">Its seconds since midnight.</param>
/// <param name="Position">Where it starts.</param>
public record TimeNode(decimal Seconds, int Position) : ExpressionNode(Position)
{
    public override string ToString() => $"(time {Seconds.ToString(CultureInfo.InvariantCulture)})";
}
