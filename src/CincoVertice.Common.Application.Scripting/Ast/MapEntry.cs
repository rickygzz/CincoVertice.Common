namespace CincoVertice.Common.Application.Scripting.Ast;

/// <summary>One name: value of a <see cref="MapExpression"/>.</summary>
public record MapEntry(Expression Name, Expression Value);
