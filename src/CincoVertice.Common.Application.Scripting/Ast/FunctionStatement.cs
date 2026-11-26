namespace CincoVertice.Common.Application.Scripting.Ast;

/// <summary>
///     function name(parameter, ...) ... end: a function the script calls as it calls a built-in one. Only at the top
///     of a script, and known before the script runs, so a call may come before it.
/// </summary>
public record FunctionStatement(
    string Name,
    IReadOnlyList<string> Parameters,
    IReadOnlyList<Statement> Body,
    int Line,
    int Column)
    : Statement(Line, Column);
