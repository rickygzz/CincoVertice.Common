namespace CincoVertice.Common.Application.Scripting.Ast;

/// <summary>break: ends the for it's in, going on after its end.</summary>
public record BreakStatement(int Line, int Column) : Statement(Line, Column);
