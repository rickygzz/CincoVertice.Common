namespace CincoVertice.Common.Application.Scripting.Models;

public enum TokenType
{
    Number,
    Text,
    Identifier,

    /// <summary>
    ///     if, elseif, else, end, for, in, break, continue, function, return, and, or, not, true, false. The value is
    ///     lower case.
    /// </summary>
    Keyword,

    /// <summary>+ - * / % = == != &lt; &lt;= &gt; &gt;=</summary>
    Operator,

    LeftParenthesis,
    RightParenthesis,
    LeftBracket,
    RightBracket,
    Comma,

    /// <summary>{ and } around a map, : between a name and its value.</summary>
    LeftBrace,
    RightBrace,
    Colon,

    /// <summary>End of a statement. Blank lines and new lines inside parentheses or brackets give none.</summary>
    NewLine,

    EndOfScript
}
