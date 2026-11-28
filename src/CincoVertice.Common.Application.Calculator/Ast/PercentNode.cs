namespace CincoVertice.Common.Application.Calculator.Ast;

/// <summary>
///     A percentage, 16%: its value is a hundredth of the number, but added to or taken from a number it's a part of
///     that number, 200 + 16% being 232.
/// </summary>
/// <param name="Operand">The number before the '%'.</param>
/// <param name="Position">Where the '%' is.</param>
public record PercentNode(ExpressionNode Operand, int Position) : ExpressionNode(Position)
{
    public override string ToString() => $"(% {Operand})";
}
