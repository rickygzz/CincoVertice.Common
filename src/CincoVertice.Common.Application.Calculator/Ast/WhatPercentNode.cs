namespace CincoVertice.Common.Application.Calculator.Ast;

/// <summary>What percentage one number is of another: 30 is what % of 120, which is 25%.</summary>
/// <param name="Part">The number before 'is'.</param>
/// <param name="Whole">The number after 'of'.</param>
/// <param name="Position">Where 'is' is.</param>
public record WhatPercentNode(ExpressionNode Part, ExpressionNode Whole, int Position) : ExpressionNode(Position)
{
    public override string ToString() => $"(what% {Part} {Whole})";
}
