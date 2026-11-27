namespace CincoVertice.Common.Application.Scripting.Ast;

/// <summary>A map literal: {name: value, ...}, each name a text.</summary>
public record MapExpression(IReadOnlyList<MapEntry> Entries, int Line, int Column) : Expression(Line, Column);
