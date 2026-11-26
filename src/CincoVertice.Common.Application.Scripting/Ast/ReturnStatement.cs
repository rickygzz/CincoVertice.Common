namespace CincoVertice.Common.Application.Scripting.Ast;

/// <summary>return, or return value: ends the function it's in, giving the value; without one, it gives nothing.</summary>
public record ReturnStatement(Expression? Value, int Line, int Column) : Statement(Line, Column);
