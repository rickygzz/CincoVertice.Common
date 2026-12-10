using CincoVertice.Common.Application.Calculator.Models;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CincoVertice.Common.Application.Calculator;

/// <summary>
///     Splits an expression into tokens.
///     <para>{Number}     ::= '$'? ({Whole} ('.' {Digit}*)? | '.' {Digit}+) ({Exponent})?
///                          | '0x' {HexDigit}+ | '0b' [01]+       // '$' only where a value starts</para>
///     <para>{Whole}      ::= {Digit}{1,3} (',' {Digit}{3})+ | {Digit}+
///                          // 3,332,000; a ',' otherwise separates values</para>
///     <para>{Exponent}   ::= [eE] [+-]? {Digit}+</para>
///     <para>{Time}       ::= {Digit}+ ':' {Digit}+</para>
///     <para>{Date}       ::= {Digit}{4} '-' {Digit}{1,2} '-' {Digit}{1,2}   // not 2026 minus 12 minus 25</para>
///     <para>{Identifier} ::= ({Letter} | '_') ({Letter} | {Digit} | '_')*</para>
///     <para>{String}     ::= '"' ({Char} | '""')* '"'      // "" inside the text is one quote</para>
///     <para>{Symbol}     ::= [+-*/%^(),=]</para>
///     <para>A '-' is always its own token; the parser decides whether it is a subtraction or a negation.</para>
/// </summary>
public partial class ExpressionTokenizer
{
    private string _expression = string.Empty;
    private int _position = 0;
    private char _currentChar = '\0';

    /// <summary>
    ///     Tokenizes the expression. The last token is always <see cref="TokenType.EndOfExpression"/>.
    /// </summary>
    /// <exception cref="ExpressionException">An invalid character or number was found.</exception>
    public List<Token> Tokenize(string? expression)
    {
        var tokens = new List<Token>();

        _expression = expression ?? string.Empty;
        _position = 0;
        _currentChar = _expression.Length > 0 ? _expression[0] : '\0';

        while (true)
        {
            SkipWhitespace();

            if (_currentChar == '\0')
            {
                break;
            }

            if (char.IsAsciiDigit(_currentChar) || _currentChar == '.')
            {
                tokens.Add(ReadNumber());
                continue;
            }

            if (char.IsLetter(_currentChar) || _currentChar == '_')
            {
                tokens.Add(ReadIdentifier());
                continue;
            }

            if (_currentChar == '"')
            {
                tokens.Add(ReadString());
                continue;
            }

            // A money sign before a number, where a value starts, as Excel copies an amount: $3,332,000.00, $ 45.10
            if (_currentChar == '$' && StartsValue(tokens) && MoneyRegex().IsMatch(_expression, _position))
            {
                Advance();
                continue;
            }

            // Operators, parentheses and argument separator
            Token token = _currentChar switch
            {
                '+' => CreateToken(TokenType.Plus, "+"),
                '-' => CreateToken(TokenType.Minus, "-"),
                '*' => CreateToken(TokenType.Multiply, "*"),
                '/' => CreateToken(TokenType.Divide, "/"),
                '%' => CreateToken(TokenType.Modulo, "%"),
                '^' => CreateToken(TokenType.Power, "^"),
                '(' => CreateToken(TokenType.LeftParenthesis, "("),
                ')' => CreateToken(TokenType.RightParenthesis, ")"),
                ',' => CreateToken(TokenType.Comma, ","),
                '=' => CreateToken(TokenType.Assign, "="),
                _ => throw new ExpressionException($"Invalid character '{_currentChar}'", _position)
            };

            tokens.Add(token);
            Advance();
        }

        tokens.Add(new Token(TokenType.EndOfExpression, string.Empty, _position));

        return tokens;
    }

    // Whether a value starts here: at the start, or after an operator, '(', ',' or '='
    private static bool StartsValue(List<Token> tokens) =>
        tokens.Count == 0
        || tokens[^1].Type is not (TokenType.Number or TokenType.Time or TokenType.Date or TokenType.String
            or TokenType.Identifier or TokenType.RightParenthesis);

    private Token ReadNumber()
    {
        int startPosition = _position;

        if (BasedRegex().Match(_expression, _position) is { Success: true } based)
        {
            return ReadBased(based.Value, startPosition);
        }

        var numberBuilder = new StringBuilder();
        bool hasDecimalPoint = false;
        bool hasGroups = false;

        while (char.IsAsciiDigit(_currentChar)
            || _currentChar == '.'
            || IsThousands(numberBuilder, hasGroups, hasDecimalPoint))
        {
            if (_currentChar == ',')
            {
                // Not part of the number: 1,000 is 1000
                hasGroups = true;
                Advance();
                continue;
            }

            if (_currentChar == '.')
            {
                if (hasDecimalPoint)
                {
                    throw new ExpressionException("Invalid number format: multiple decimal points", _position);
                }

                hasDecimalPoint = true;
            }

            numberBuilder.Append(_currentChar);
            Advance();
        }

        string numberString = numberBuilder.ToString();

        // Four digits, then -month-day, is a date
        Match rest = DateRestRegex().Match(_expression, _position);

        if (!hasDecimalPoint && !hasGroups && numberString.Length == 4 && rest.Success)
        {
            for (int i = 0; i < rest.Length; i++)
            {
                Advance();
            }

            return new Token(TokenType.Date, numberString + rest.Value, startPosition);
        }

        if (_currentChar == ':' && !hasDecimalPoint && !hasGroups)
        {
            return ReadTime(numberString, startPosition);
        }

        if (numberString == ".")
        {
            throw new ExpressionException("Invalid number format '.'", startPosition);
        }

        // An exponent: 1e3, 2.5E-4
        if (ExponentRegex().Match(_expression, _position) is { Success: true } exponent)
        {
            numberString += exponent.Value;

            for (int i = 0; i < exponent.Length; i++)
            {
                Advance();
            }
        }

        // Only digits, one '.' and an exponent remain, so a failure means it does not fit in a decimal
        if (!decimal.TryParse(
            numberString,
            NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
            CultureInfo.InvariantCulture,
            out decimal number))
        {
            string written = _expression[startPosition.._position];

            throw new ExpressionException($"Number is too large '{written}'", startPosition);
        }

        // The parser reads digits and a point: an exponent is written out
        return new Token(
            TokenType.Number,
            hasGroups || numberString.Length != numberBuilder.Length
                ? number.ToString(CultureInfo.InvariantCulture)
                : numberString,
            startPosition);
    }

    /// <summary>
    ///     Whether a ',' here groups thousands: 3 digits after it, and no more, in the whole part of a number whose
    ///     digits before its first ',' are 1 to 3, not starting with 0. So 1,000 and 3,332,000.00 are numbers, and
    ///     max(1,2), max(1, 234) and min(0,100) have two values; but max(1,234) is one, 1234.
    /// </summary>
    /// <param name="digitsSoFar">The digits read; the commas aren't among them.</param>
    /// <param name="hasGroups">Whether a ',' grouped thousands already, after 1 to 3 digits.</param>
    private bool IsThousands(StringBuilder digitsSoFar, bool hasGroups, bool hasDecimalPoint) =>
        _currentChar == ','
        && !hasDecimalPoint
        && (hasGroups || (digitsSoFar.Length is >= 1 and <= 3 && digitsSoFar[0] != '0'))
        && GroupRegex().IsMatch(_expression, _position);

    /// <summary>A whole number in hexadecimal or binary: 0xFF, 0b101.</summary>
    private Token ReadBased(string text, int startPosition)
    {
        for (int i = 0; i < text.Length; i++)
        {
            Advance();
        }

        int toBase = char.ToLowerInvariant(text[1]) == 'x' ? 16 : 2;
        decimal value = 0;

        try
        {
            foreach (char digit in text[2..])
            {
                value = checked((value * toBase) + Convert.ToInt32(digit.ToString(), 16));
            }
        }
        catch (OverflowException)
        {
            throw new ExpressionException($"Number is too large '{text}'", startPosition);
        }

        return new Token(TokenType.Number, value.ToString(CultureInfo.InvariantCulture), startPosition);
    }

    /// <summary>
    ///     Reads the minutes of a time such as 10:30, after its hours. The parser checks the values.
    /// </summary>
    private Token ReadTime(string hours, int startPosition)
    {
        // Skip ':'
        Advance();

        int minutesPosition = _position;

        while (char.IsAsciiDigit(_currentChar))
        {
            Advance();
        }

        if (_position == minutesPosition)
        {
            throw new ExpressionException("Expected minutes after ':'", _position);
        }

        return new Token(TokenType.Time, $"{hours}:{_expression[minutesPosition.._position]}", startPosition);
    }

    private Token ReadIdentifier()
    {
        int startPosition = _position;

        while (char.IsLetter(_currentChar) || char.IsAsciiDigit(_currentChar) || _currentChar == '_')
        {
            Advance();
        }

        return new Token(TokenType.Identifier, _expression[startPosition.._position], startPosition);
    }

    /// <summary>
    ///     Reads text in double quotes. The token value is the text without the quotes, with "" turned into ".
    /// </summary>
    private Token ReadString()
    {
        int startPosition = _position;
        var textBuilder = new StringBuilder();

        // Skip opening quote
        Advance();

        while (true)
        {
            // Check the length, not '\0': the text itself may contain a '\0'
            if (_position >= _expression.Length)
            {
                throw new ExpressionException("Text is missing its closing quote", startPosition);
            }

            if (_currentChar == '"')
            {
                bool isEscapedQuote = _position + 1 < _expression.Length && _expression[_position + 1] == '"';

                if (!isEscapedQuote)
                {
                    // Skip closing quote
                    Advance();
                    break;
                }

                // Skip the first quote of ""; the second one is added below
                Advance();
            }

            textBuilder.Append(_currentChar);
            Advance();
        }

        return new Token(TokenType.String, textBuilder.ToString(), startPosition);
    }

    private Token CreateToken(TokenType type, string value)
    {
        return new Token(type, value, _position);
    }

    private void SkipWhitespace()
    {
        while (char.IsWhiteSpace(_currentChar))
        {
            Advance();
        }
    }

    // The -12-25 of 2026-12-25, right where the year ends; not a part of a longer number
    [GeneratedRegex(@"\G-\d{1,2}-\d{1,2}(?![\d.:])")]
    private static partial Regex DateRestRegex();

    // A group of thousands after a ',': exactly 3 digits
    [GeneratedRegex(@"\G,\d{3}(?!\d)")]
    private static partial Regex GroupRegex();

    [GeneratedRegex(@"\G[eE][+-]?\d+(?![\w.])")]
    private static partial Regex ExponentRegex();

    // 0x then hexadecimal digits, or 0b then binary ones, not followed by more of a name
    [GeneratedRegex(@"\G0(?:[xX][0-9a-fA-F]+|[bB][01]+)(?![\w.])")]
    private static partial Regex BasedRegex();

    // '$' before a number, maybe with spaces between
    [GeneratedRegex(@"\G\$\s*[\d.]")]
    private static partial Regex MoneyRegex();

    private void Advance()
    {
        _position++;
        _currentChar = _position < _expression.Length ? _expression[_position] : '\0';
    }
}
