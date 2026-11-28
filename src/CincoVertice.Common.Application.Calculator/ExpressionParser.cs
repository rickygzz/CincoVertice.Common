using CincoVertice.Common.Application.Calculator.Ast;
using CincoVertice.Common.Application.Calculator.Functions;
using CincoVertice.Common.Application.Calculator.Models;
using System.Globalization;
using System.Text;

namespace CincoVertice.Common.Application.Calculator;

/// <summary>
///     Builds a syntax tree from the tokens returned by <see cref="ExpressionTokenizer"/> (recursive descent).
///     <para>{Line}       ::= ({Identifier} '=')? {Calculation}   // x = 5 keeps 5 in x</para>
///     <para>{Calculation} ::= {TimeConversion}
///                          | {Expression} ({Unit}? 'to' {Unit} | 'is' 'what' '%' 'of' {Expression})?
///                          // no unit before 'to' for a length of time: 2 h + 30 min to min</para>
///     <para>{Unit}       ::= {Identifier} ('/' {Identifier} | '^' {Number})?</para>
///     <para>{TimeConversion} ::= ({Time} ('am' | 'pm')? | {Number} ('am' | 'pm') | 'now') {Zone}? 'to' {Zone}</para>
///     <para>{Zone}       ::= {Identifier} ('/' {Identifier} | {Identifier})* (('+' | '-') ({Number} | {Time}))?
///                          // the offset only after UTC or GMT; the words stop at 'to'</para>
///     <para>{Expression} ::= {Term} (('+' | '-') {Term})*</para>
///     <para>{Term}       ::= {Unary} (('*' | '/' | '%') {Unary})*</para>
///     <para>{Unary}      ::= ('+' | '-') {Unary} | {Power} ('%' ('of' {Unary})?)?
///                          // a '%' with no value after it is a percentage: 200 + 16%, 15% of 200;
///                          // 7 % 3 is a remainder</para>
///     <para>{Power}      ::= {Primary} ('^' {Unary})?</para>
///     <para>{Primary}    ::= {Number} {DurationUnit}?    // 30 d, 2 wk, 1 yr, 2 h, 90 min; before 'to', only after
///                                                       // another length: 2 h + 30 min to min, but 3 h to min
///                          | ({Time} | {Number}) ('am' | 'pm')?   // a time of day: 17:30, 5 pm
///                          | {Date}
///                          | {String}
///                          | {Identifier} ('(' ({Expression} (',' {Expression})*)? ')')?
///                          | '(' {Expression} ')'</para>
///     <para>Power is right-associative and binds tighter than a leading sign: 2^3^2 = 2^9, -2^2 = -4, 2^-1 = 0.5.</para>
/// </summary>
public class ExpressionParser
{
    private const string NowWord = "now";

    private IReadOnlyList<Token> _tokens = [];
    private int _index;

    // A length of time was read: one more before 'to' is a length too, which 'to' converts with the others
    private bool _hasDuration;

    private Token Current => _tokens[_index];

    private Token Next => _tokens[Math.Min(_index + 1, _tokens.Count - 1)];

    /// <summary>
    ///     Parses the tokens of a whole expression.
    /// </summary>
    /// <param name="tokens">Tokens, ending with <see cref="TokenType.EndOfExpression"/>.</param>
    /// <exception cref="ExpressionException">The expression is empty or has a syntax error.</exception>
    public ExpressionNode Parse(IReadOnlyList<Token> tokens)
    {
        if (tokens.Count == 0 || tokens[^1].Type != TokenType.EndOfExpression)
        {
            throw new ArgumentException("Tokens must end with EndOfExpression.", nameof(tokens));
        }

        _tokens = tokens;
        _index = 0;
        _hasDuration = false;

        if (Current.Type == TokenType.EndOfExpression)
        {
            throw new ExpressionException("Empty expression", Current.Position);
        }

        ExpressionNode node = Current.Type == TokenType.Identifier && Next.Type == TokenType.Assign
            ? ParseAssignment()
            : ParseCalculation();

        if (Current.Type != TokenType.EndOfExpression)
        {
            throw new ExpressionException($"Unexpected '{Current.Value}'", Current.Position);
        }

        return node;
    }

    private ExpressionNode ParseCalculation()
    {
        ExpressionNode node = StartsWithTime() ? ParseTimeConversion() : ParseExpression();

        if (node is TimeConversionNode || Current.Type != TokenType.Identifier)
        {
            return node;
        }

        return IsWord(Current, "is") ? ParseWhatPercent(node) : ParseConversion(node);
    }

    // 30 is what % of 120
    private WhatPercentNode ParseWhatPercent(ExpressionNode part)
    {
        Token isWord = Current;
        Advance();

        if (!IsWord(Current, "what") || Next.Type != TokenType.Modulo)
        {
            throw new ExpressionException("Write it as 30 is what % of 120", isWord.Position);
        }

        Advance();
        Advance();

        if (!IsWord(Current, "of"))
        {
            throw new ExpressionException("Expected 'of' after 'what %'", Current.Position);
        }

        Advance();

        return new WhatPercentNode(part, ParseExpression(), isWord.Position);
    }

    /// <summary>A name, '=' and what it keeps; not a name the calculator has, which it would hide.</summary>
    private AssignmentNode ParseAssignment()
    {
        Token name = Current;

        if (ReservedAs(name.Value) is string reason)
        {
            throw new ExpressionException($"'{name.Value}' is {reason}, so it can't be given a value", name.Position);
        }

        Advance();
        Advance();

        if (Current.Type == TokenType.EndOfExpression)
        {
            throw new ExpressionException("Expected a value after '='", Current.Position);
        }

        ExpressionNode value = ParseCalculation();

        if (value is TimeConversionNode)
        {
            throw new ExpressionException("A time in another place can't be kept in a name", value.Position);
        }

        return new AssignmentNode(name.Value, value, name.Position);
    }

    /// <returns>What the name already is to the calculator; null for a name free to use.</returns>
    private static string? ReservedAs(string name)
    {
        if (BuiltIns.Constants.ContainsKey(name))
        {
            return "a constant";
        }

        if (BuiltIns.Functions.ContainsKey(name) || BuiltIns.TextFunctions.Contains(name))
        {
            return "a function";
        }

        return name.ToLowerInvariant() switch
        {
            ExpressionCalculator.LastAnswerName => "the last answer",
            ExpressionCalculator.TodayName => "today's date",
            NowWord or "to" or "am" or "pm" => "a word the calculator uses",
            _ => null,
        };
    }

    /// <returns>
    ///     The months, days and seconds in one of the unit, for the units of a length of time; null for any other.
    /// </returns>
    private static (decimal Months, decimal Days, decimal Seconds)? DurationUnit(string name) =>
        name.ToLowerInvariant() switch
    {
        "s" or "sec" or "secs" or "second" or "seconds" => (0, 0, 1),
        "min" or "mins" or "minute" or "minutes" => (0, 0, 60),
        "h" or "hr" or "hrs" or "hour" or "hours" => (0, 0, 3600),
        "d" or "day" or "days" => (0, 1, 0),
        "w" or "wk" or "week" or "weeks" => (0, 7, 0),
        "mo" or "month" or "months" => (1, 0, 0),
        "y" or "yr" or "year" or "years" => (12, 0, 0),
        _ => null,
    };

    private ConversionNode ParseConversion(ExpressionNode value)
    {
        Token fromToken = Current;
        string? from = null;

        // No unit before 'to': the value is a length of time, which has its own
        if (!IsToWord(fromToken))
        {
            from = ParseUnit();
        }
        else if (!_hasDuration)
        {
            throw new ExpressionException("Expected a unit before 'to'", fromToken.Position);
        }

        if (!IsToWord(Current))
        {
            throw new ExpressionException($"Expected 'to' after '{from}'", fromToken.Position);
        }

        Token toWord = Current;
        Advance();

        Token toToken = Current;

        if (toToken.Type != TokenType.Identifier)
        {
            throw new ExpressionException("Expected a unit after 'to'", toToken.Position);
        }

        return new ConversionNode(value, from, fromToken.Position, ParseUnit(), toToken.Position, toWord.Position);
    }

    /// <summary>
    ///     Reads a unit's name, which can have an operator in it: km/h, m^2.
    /// </summary>
    private string ParseUnit()
    {
        string name = Current.Value;
        Advance();

        Token next = _tokens[Math.Min(_index + 1, _tokens.Count - 1)];

        if ((Current.Type == TokenType.Divide && next.Type == TokenType.Identifier)
            || (Current.Type == TokenType.Power && next.Type == TokenType.Number))
        {
            name += Current.Value + next.Value;
            Advance();
            Advance();
        }

        return name;
    }

    /// <summary>
    ///     A time conversion starts with a time (10:30, 3 pm) or 'now', then a place or 'to'. A number without am or
    ///     pm is a number: 3 h to min. A time followed by anything else is a time of day to calculate with:
    ///     17:30 - 9:15, now + 90 min.
    /// </summary>
    private bool StartsWithTime()
    {
        int after = Current.Type switch
        {
            TokenType.Time => IsHalfOfDay(Next) ? 2 : 1,
            TokenType.Number when IsHalfOfDay(Next) => 2,
            TokenType.Identifier when IsWord(Current, NowWord) => 1,
            _ => 0,
        };

        return after > 0 && _tokens[Math.Min(_index + after, _tokens.Count - 1)].Type == TokenType.Identifier;
    }

    private TimeConversionNode ParseTimeConversion()
    {
        Token timeToken = Current;
        TimeOnly? time = null;
        bool twelveHour = false;

        if (timeToken.Type == TokenType.Identifier)
        {
            // now
            Advance();
        }
        else
        {
            (time, twelveHour) = ParseTime();
        }

        string? from = null;
        Token fromToken = Current;

        if (!IsToWord(fromToken))
        {
            if (fromToken.Type != TokenType.Identifier)
            {
                throw new ExpressionException("Expected a time zone or 'to' after the time", fromToken.Position);
            }

            from = ParseTimeZone();

            // The time zone's words go on until 'to', so only something else can stop them
            if (!IsToWord(Current))
            {
                throw new ExpressionException($"Expected 'to' after '{from}'", Current.Position);
            }
        }

        Token toWord = Current;
        Advance();

        Token toToken = Current;

        if (toToken.Type != TokenType.Identifier)
        {
            throw new ExpressionException("Expected a time zone after 'to'", toToken.Position);
        }

        string to = ParseTimeZone();

        return new TimeConversionNode(
            time,
            twelveHour,
            timeToken.Position,
            from,
            fromToken.Position,
            to,
            toToken.Position,
            toWord.Position);
    }

    /// <summary>
    ///     Reads a time: 10:30 or 22:30 (24-hour), or 10 pm or 10:30 pm (12-hour).
    /// </summary>
    private (TimeOnly Time, bool TwelveHour) ParseTime()
    {
        Token token = Current;
        Advance();

        string[] parts = token.Value.Split(':');

        if (parts[0].Contains('.'))
        {
            throw new ExpressionException("Write a time as 10:30 or 10:30 pm", token.Position);
        }

        bool twelveHour = IsHalfOfDay(Current);
        bool pm = twelveHour && Current.Value.Equals("pm", StringComparison.OrdinalIgnoreCase);

        if (twelveHour)
        {
            Advance();
        }

        int lowest = twelveHour ? 1 : 0;
        int highest = twelveHour ? 12 : 23;

        if (!int.TryParse(parts[0], CultureInfo.InvariantCulture, out int hours) || hours < lowest || hours > highest)
        {
            string message = twelveHour
                ? "With am or pm, the hour must be from 1 to 12"
                : "The hour must be from 0 to 23";
            throw new ExpressionException(message, token.Position);
        }

        int minutes = 0;

        if (parts.Length > 1)
        {
            int minutesPosition = token.Position + parts[0].Length + 1;

            if (parts[1].Length != 2 || !int.TryParse(parts[1], CultureInfo.InvariantCulture, out minutes)
                || minutes > 59)
            {
                throw new ExpressionException("The minutes must be two digits, from 00 to 59", minutesPosition);
            }
        }

        if (twelveHour)
        {
            // 12 am is midnight and 12 pm is noon
            hours = hours % 12 + (pm ? 12 : 0);
        }

        return (new TimeOnly(hours, minutes), twelveHour);
    }

    /// <summary>
    ///     Reads a place or time zone, which can have several words (Sao Paulo), slashes (America/Lima) and, after
    ///     UTC or GMT, an offset (UTC-5, UTC+5:30).
    /// </summary>
    private string ParseTimeZone()
    {
        var name = new StringBuilder(Current.Value);
        Advance();

        while (true)
        {
            if (Current.Type == TokenType.Divide && Next.Type == TokenType.Identifier)
            {
                name.Append('/').Append(Next.Value);
                Advance();
                Advance();
            }
            else if (Current.Type == TokenType.Identifier && !IsToWord(Current))
            {
                name.Append(' ').Append(Current.Value);
                Advance();
            }
            else
            {
                break;
            }
        }

        string text = name.ToString();
        bool isUtc = text.Equals("utc", StringComparison.OrdinalIgnoreCase)
            || text.Equals("gmt", StringComparison.OrdinalIgnoreCase);

        if (isUtc && Current.Type is TokenType.Plus or TokenType.Minus
            && Next.Type is TokenType.Number or TokenType.Time)
        {
            name.Append(Current.Value).Append(Next.Value);
            Advance();
            Advance();
        }

        return name.ToString();
    }

    private static bool IsHalfOfDay(Token token) =>
        token.Type == TokenType.Identifier
        && (token.Value.Equals("am", StringComparison.OrdinalIgnoreCase)
            || token.Value.Equals("pm", StringComparison.OrdinalIgnoreCase));

    private static bool IsToWord(Token token) => IsWord(token, "to");

    private static bool IsWord(Token token, string word) =>
        token.Type == TokenType.Identifier && token.Value.Equals(word, StringComparison.OrdinalIgnoreCase);

    private ExpressionNode ParseExpression()
    {
        ExpressionNode left = ParseTerm();

        while (Current.Type is TokenType.Plus or TokenType.Minus)
        {
            Token op = Current;
            Advance();

            ExpressionNode right = ParseTerm();

            BinaryOperator binaryOperator = op.Type == TokenType.Plus ? BinaryOperator.Add : BinaryOperator.Subtract;
            left = new BinaryNode(binaryOperator, left, right, op.Position);
        }

        return left;
    }

    private ExpressionNode ParseTerm()
    {
        ExpressionNode left = ParseUnary();

        while (Current.Type is TokenType.Multiply or TokenType.Divide or TokenType.Modulo)
        {
            Token op = Current;
            Advance();

            ExpressionNode right = ParseUnary();

            BinaryOperator binaryOperator = op.Type switch
            {
                TokenType.Multiply => BinaryOperator.Multiply,
                TokenType.Divide => BinaryOperator.Divide,
                _ => BinaryOperator.Modulo
            };
            left = new BinaryNode(binaryOperator, left, right, op.Position);
        }

        return left;
    }

    private ExpressionNode ParseUnary()
    {
        if (Current.Type is TokenType.Plus or TokenType.Minus)
        {
            Token op = Current;
            Advance();

            ExpressionNode operand = ParseUnary();

            UnaryOperator unaryOperator = op.Type == TokenType.Plus ? UnaryOperator.Plus : UnaryOperator.Negate;
            return new UnaryNode(unaryOperator, operand, op.Position);
        }

        return ParsePercent(ParsePower());
    }

    /// <summary>
    ///     A '%' with no value right after it makes a percentage: 16%, 200 + 16%, 15% of 200. With a value after it,
    ///     it's left for the remainder: 7 % 3.
    /// </summary>
    private ExpressionNode ParsePercent(ExpressionNode value)
    {
        bool isPercent = Current.Type == TokenType.Modulo
            && (IsWord(Next, "of")
                || Next.Type is not (TokenType.Number or TokenType.Identifier or TokenType.LeftParenthesis
                    or TokenType.Date or TokenType.Time or TokenType.String));

        if (!isPercent)
        {
            return value;
        }

        Token sign = Current;
        Advance();
        var percent = new PercentNode(value, sign.Position);

        if (!IsWord(Current, "of"))
        {
            return percent;
        }

        Token of = Current;
        Advance();

        return new BinaryNode(BinaryOperator.Multiply, percent, ParseUnary(), of.Position);
    }

    private ExpressionNode ParsePower()
    {
        ExpressionNode left = ParsePrimary();

        if (Current.Type == TokenType.Power)
        {
            Token op = Current;
            Advance();

            // Unary (not Primary) makes ^ right-associative and allows a signed exponent: 2^3^2, 2^-1
            ExpressionNode right = ParseUnary();

            return new BinaryNode(BinaryOperator.Power, left, right, op.Position);
        }

        return left;
    }

    private ExpressionNode ParsePrimary()
    {
        Token token = Current;

        switch (token.Type)
        {
            case TokenType.Number when IsHalfOfDay(Next):
            case TokenType.Time:
                (TimeOnly time, _) = ParseTime();

                // Two times are a length apart: (17:30 - 9:15) to min
                _hasDuration = true;

                return new TimeNode((decimal)time.ToTimeSpan().TotalSeconds, token.Position);

            case TokenType.Number:
                Advance();
                // Already validated by the tokenizer
                decimal number = decimal.Parse(
                    token.Value,
                    NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture);

                // A length of time: 30 d, 2 h; but 1 d to h is a conversion, unless it adds to another length
                if (Current.Type == TokenType.Identifier
                    && (!IsToWord(Next) || _hasDuration)
                    && DurationUnit(Current.Value) is (decimal months, decimal days, decimal seconds))
                {
                    Advance();
                    _hasDuration = true;

                    return new DurationNode(number * months, number * days, token.Position, number * seconds);
                }

                return new NumberNode(number, token.Position);

            case TokenType.Date:
                Advance();

                return DateOnly.TryParseExact(
                    token.Value,
                    "yyyy-M-d",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out DateOnly date)
                    ? new DateNode(date, token.Position)
                    : throw new ExpressionException($"There's no such date as {token.Value}", token.Position);

            case TokenType.String:
                // Allowed anywhere by the grammar; the evaluator only accepts it as a function argument
                Advance();
                return new StringNode(token.Value, token.Position);

            case TokenType.Identifier:
                Advance();
                return Current.Type == TokenType.LeftParenthesis
                    ? ParseFunctionCall(token)
                    : new IdentifierNode(token.Value, token.Position);

            case TokenType.LeftParenthesis:
                Advance();
                ExpressionNode node = ParseExpression();
                Expect(TokenType.RightParenthesis, "Expected ')'");
                return node;

            case TokenType.EndOfExpression:
                throw new ExpressionException("Unexpected end of expression", token.Position);

            default:
                throw new ExpressionException($"Unexpected '{token.Value}'", token.Position);
        }
    }

    private FunctionCallNode ParseFunctionCall(Token name)
    {
        // Skip '('
        Advance();

        var arguments = new List<ExpressionNode>();

        if (Current.Type != TokenType.RightParenthesis)
        {
            arguments.Add(ParseExpression());

            while (Current.Type == TokenType.Comma)
            {
                Advance();
                arguments.Add(ParseExpression());
            }
        }

        Expect(TokenType.RightParenthesis, arguments.Count == 0 ? "Expected ')'" : "Expected ',' or ')'");

        return new FunctionCallNode(name.Value, arguments, name.Position);
    }

    private void Expect(TokenType type, string message)
    {
        if (Current.Type != type)
        {
            throw new ExpressionException(message, Current.Position);
        }

        Advance();
    }

    private void Advance()
    {
        // Never move past EndOfExpression
        if (_index < _tokens.Count - 1)
        {
            _index++;
        }
    }
}
