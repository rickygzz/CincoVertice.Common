namespace CincoVertice.Common.Application.Scripting.Ast;

/// <summary>continue: goes on with the next item of the for it's in.</summary>
public record ContinueStatement(int Line, int Column) : Statement(Line, Column);
