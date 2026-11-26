namespace CincoVertice.Common.Application.Scripting.Ast;

/// <summary>for name in list ... end: runs Body once for each item of the list, with the item in the variable.</summary>
public record ForStatement(string Variable, Expression List, IReadOnlyList<Statement> Body, int Line, int Column)
    : Statement(Line, Column);
