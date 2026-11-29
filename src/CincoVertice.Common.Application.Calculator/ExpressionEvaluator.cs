using CincoVertice.Common.Application.Calculator.Ast;
using CincoVertice.Common.Application.Calculator.Conversions;
using CincoVertice.Common.Application.Calculator.Functions;
using CincoVertice.Common.Application.Calculator.Models;
using CincoVertice.Common.Application.Calculator.Network;

namespace CincoVertice.Common.Application.Calculator;

/// <summary>
///     Calculates the value of a syntax tree built by <see cref="ExpressionParser"/>: a number, a date, or a length of
///     time. A date moves by a length of time or a number of days; two dates are a length of time apart.
/// </summary>
public class ExpressionEvaluator
{
    // Enough for any practical conversion, instead of the 28 decimals of a result like 1 km to mi
    private const int ConversionSignificantDigits = 10;

    private static readonly IReadOnlyDictionary<string, CalculatorValue> _noNames =
        new Dictionary<string, CalculatorValue>();

    private readonly INetworkAddressReader _network;
    private readonly TimeProvider _clock;

    public ExpressionEvaluator()
        : this(new SystemNetworkAddressReader())
    {
    }

    /// <param name="network">Gives ipconfig() the computer's addresses.</param>
    /// <param name="clock">Gives unix() and cron() the time and the local time zone; the computer's when null.</param>
    public ExpressionEvaluator(INetworkAddressReader network, TimeProvider? clock = null)
    {
        _network = network;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>
    ///     The PDF a line of base64topdf("JVBERi0...") stands for, for the caller to save: the function goes alone on
    ///     its line, since what it gives is a file, not a value.
    /// </summary>
    /// <exception cref="ExpressionException">It isn't base64, or not a PDF's.</exception>
    public CalculatedFileModel EvaluatePdf(
        FunctionCallNode node,
        IReadOnlyDictionary<string, CalculatorValue> names,
        DateOnly today)
    {
        ExpectArguments(node, 1, 1);
        ExpressionNode argument = node.Arguments[0];
        string base64 = TextOf(ValueOf(argument, names, today), argument.Position);
        byte[] bytes = Run(argument.Position, () => Encodings.FromBase64(base64));

        // Every PDF starts so
        if (bytes.Length < 5 || !bytes.AsSpan(0, 5).SequenceEqual("%PDF-"u8))
        {
            throw new ExpressionException("That base64 isn't a PDF's: a PDF starts with %PDF-", argument.Position);
        }

        return new CalculatedFileModel(bytes, "PDF", ".pdf");
    }

    /// <summary>The number an expression gives, with no names but the constants; today is the computer's.</summary>
    /// <exception cref="ExpressionException">
    ///     Division by zero, overflow, unknown name or function, wrong argument count, invalid function input, a unit
    ///     that is unknown or can't be converted to the other, or a value that isn't a number.
    /// </exception>
    public decimal Evaluate(ExpressionNode node) =>
        NumberOf(Evaluate(node, _noNames, DateOnly.FromDateTime(DateTime.Today)), node.Position);

    /// <param name="node">What to calculate.</param>
    /// <param name="names">The values of the names it can use, such as the last answer; any letter case.</param>
    /// <param name="today">What today is.</param>
    /// <exception cref="ExpressionException">The calculation can't be done.</exception>
    public CalculatorValue Evaluate(
        ExpressionNode node,
        IReadOnlyDictionary<string, CalculatorValue> names,
        DateOnly today) => node switch
    {
        NumberNode number => CalculatorValue.FromNumber(number.Value),
        DateNode date => CalculatorValue.FromDate(date.Date),
        DurationNode duration => CalculatorValue.FromDuration(duration.Months, duration.Days, duration.Seconds),
        TimeNode time => CalculatorValue.FromTime(time.Seconds),
        PercentNode percent => CalculatorValue.FromNumber(
            NumberOf(Evaluate(percent.Operand, names, today), percent.Operand.Position) / 100),
        WhatPercentNode what => EvaluateWhatPercent(what, names, today),
        IdentifierNode identifier => EvaluateIdentifier(identifier, names, today),
        UnaryNode unary => EvaluateUnary(unary, names, today),
        BinaryNode binary => EvaluateBinary(binary, names, today),
        FunctionCallNode functionCall => EvaluateFunctionCall(functionCall, names, today),
        ConversionNode conversion => EvaluateConversion(conversion, names, today),
        AssignmentNode assignment => Evaluate(assignment.Value, names, today),
        // Written by ExpressionCalculator.Calculate instead
        TimeConversionNode time => throw new ExpressionException("A time has no number value", time.Position),
        // A text is only valid as a function argument (see EvaluateArgument)
        StringNode text => throw new ExpressionException("Text can only be used as a function argument", text.Position),
        _ => throw new ArgumentException($"Unknown node type '{node.GetType().Name}'", nameof(node))
    };

    private static decimal NumberOf(CalculatorValue value, int position) => value.Kind switch
    {
        CalculatorValueKind.Number => value.Number,
        CalculatorValueKind.Date => throw new ExpressionException("Expected a number, not a date", position),
        CalculatorValueKind.Text => throw new ExpressionException("Expected a number, not a text", position),
        CalculatorValueKind.Time => throw new ExpressionException("Expected a number, not a time", position),
        _ => throw new ExpressionException("Expected a number, not a length of time", position),
    };

    // 30 is what % of 120: 25, which the calculator shows as 25%
    private CalculatorValue EvaluateWhatPercent(
        WhatPercentNode node,
        IReadOnlyDictionary<string, CalculatorValue> names,
        DateOnly today)
    {
        decimal part = NumberOf(Evaluate(node.Part, names, today), node.Part.Position);
        decimal whole = NumberOf(Evaluate(node.Whole, names, today), node.Whole.Position);

        return CalculatorValue.FromNumber(Calculate(node.Position, () => part / whole * 100));
    }

    private CalculatorValue EvaluateIdentifier(
        IdentifierNode node,
        IReadOnlyDictionary<string, CalculatorValue> names,
        DateOnly today)
    {
        if (BuiltIns.Constants.TryGetValue(node.Name, out decimal value))
        {
            return CalculatorValue.FromNumber(value);
        }

        if (node.Name.Equals(ExpressionCalculator.TodayName, StringComparison.OrdinalIgnoreCase))
        {
            return CalculatorValue.FromDate(today);
        }

        // The time now, to the minute: now + 90 min
        if (node.Name.Equals(ExpressionCalculator.NowName, StringComparison.OrdinalIgnoreCase))
        {
            TimeSpan now = _clock.GetLocalNow().TimeOfDay;

            return CalculatorValue.FromTime((now.Hours * 3600) + (now.Minutes * 60));
        }

        if (names.FirstOrDefault(name => name.Key.Equals(node.Name, StringComparison.OrdinalIgnoreCase))
            is { Value: { } named })
        {
            return named;
        }

        throw new ExpressionException(
            node.Name.Equals(ExpressionCalculator.LastAnswerName, StringComparison.OrdinalIgnoreCase)
                ? "There's no last answer yet"
                : $"Unknown name '{node.Name}'",
            node.Position);
    }

    private CalculatorValue EvaluateUnary(
        UnaryNode node,
        IReadOnlyDictionary<string, CalculatorValue> names,
        DateOnly today)
    {
        CalculatorValue operand = Evaluate(node.Operand, names, today);

        if (node.Operator == UnaryOperator.Plus)
        {
            return operand;
        }

        // decimal is symmetric, so negation cannot overflow
        return operand.Kind switch
        {
            CalculatorValueKind.Number => CalculatorValue.FromNumber(-operand.Number),
            CalculatorValueKind.Duration =>
                CalculatorValue.FromDuration(-operand.Months, -operand.Days, -operand.Seconds),
            CalculatorValueKind.Text => throw new ExpressionException("A text can't be negative", node.Position),
            CalculatorValueKind.Time => throw new ExpressionException("A time can't be negative", node.Position),
            _ => throw new ExpressionException("A date can't be negative", node.Position),
        };
    }

    private CalculatorValue EvaluateBinary(
        BinaryNode node,
        IReadOnlyDictionary<string, CalculatorValue> names,
        DateOnly today)
    {
        CalculatorValue left = Evaluate(node.Left, names, today);

        // A percentage added to or taken from a number is a part of that number: 200 + 16% is 232, 200 + -10% 180
        if (node.Operator is BinaryOperator.Add or BinaryOperator.Subtract
            && SignedPercent(node.Right) is (PercentNode percent, int percentSign)
            && left.Kind == CalculatorValueKind.Number)
        {
            decimal rate = NumberOf(Evaluate(percent.Operand, names, today), percent.Operand.Position) / 100;
            decimal sign = (node.Operator == BinaryOperator.Add ? 1 : -1) * percentSign;

            return CalculatorValue.FromNumber(Calculate(node.Position, () => left.Number * (1 + (sign * rate))));
        }

        CalculatorValue right = Evaluate(node.Right, names, today);

        if (left.Kind == CalculatorValueKind.Number && right.Kind == CalculatorValueKind.Number)
        {
            return CalculatorValue.FromNumber(Calculate(node.Position, () => node.Operator switch
            {
                BinaryOperator.Add => left.Number + right.Number,
                BinaryOperator.Subtract => left.Number - right.Number,
                BinaryOperator.Multiply => left.Number * right.Number,
                BinaryOperator.Divide => left.Number / right.Number,
                // Result has the sign of the dividend: -7 % 3 = -1
                BinaryOperator.Modulo => left.Number % right.Number,
                BinaryOperator.Power => DecimalMath.Pow(left.Number, right.Number),
                _ => throw new ArgumentOutOfRangeException(nameof(node), node.Operator, null)
            }));
        }

        return EvaluateTime(node, left, right);
    }

    /// <summary>
    ///     Dates, times and lengths of time: a date and a length of time, or a number of days, make a date; two dates a
    ///     length of time; a time and a length of time a time; two times a length (17:30 - 9:15, and 1:30 + 2:45 as
    ///     two lengths); two lengths of time another; and a length of time, or a time taken as one, can be multiplied
    ///     or divided by a number.
    /// </summary>
    private static CalculatorValue EvaluateTime(BinaryNode node, CalculatorValue left, CalculatorValue right)
    {
        CalculatorValueKind leftKind = left.Kind;
        CalculatorValueKind rightKind = right.Kind;
        const CalculatorValueKind Time = CalculatorValueKind.Time;
        const CalculatorValueKind Duration = CalculatorValueKind.Duration;
        const CalculatorValueKind Number = CalculatorValueKind.Number;
        int sign = node.Operator == BinaryOperator.Subtract ? -1 : 1;

        return (node.Operator, leftKind, rightKind) switch
        {
            (BinaryOperator.Add or BinaryOperator.Subtract, Time, Duration) =>
                CalculatorValue.FromTime(left.Seconds + (sign * SecondsOf(right, node.Position))),
            (BinaryOperator.Add, Duration, Time) =>
                CalculatorValue.FromTime(right.Seconds + SecondsOf(left, node.Position)),
            (BinaryOperator.Add or BinaryOperator.Subtract, Time, Time) =>
                CalculatorValue.FromDuration(0, 0, left.Seconds + (sign * right.Seconds)),
            (BinaryOperator.Multiply, Time, Number) =>
                CalculatorValue.FromDuration(0, 0, Calculate(node.Position, () => left.Seconds * right.Number)),
            (BinaryOperator.Multiply, Number, Time) =>
                CalculatorValue.FromDuration(0, 0, Calculate(node.Position, () => right.Seconds * left.Number)),
            (BinaryOperator.Divide, Time, Number) =>
                CalculatorValue.FromDuration(0, 0, Calculate(node.Position, () => left.Seconds / right.Number)),
            (BinaryOperator.Add or BinaryOperator.Subtract, CalculatorValueKind.Date, CalculatorValueKind.Number
                or CalculatorValueKind.Duration) =>
                Moved(left.Date, right, node.Operator == BinaryOperator.Subtract ? -1 : 1, node.Position),
            (BinaryOperator.Add, CalculatorValueKind.Number or CalculatorValueKind.Duration,
                CalculatorValueKind.Date) =>
                Moved(right.Date, left, 1, node.Position),
            (BinaryOperator.Subtract, CalculatorValueKind.Date, CalculatorValueKind.Date) =>
                CalculatorValue.FromDuration(0, left.Date.DayNumber - right.Date.DayNumber),
            (BinaryOperator.Add or BinaryOperator.Subtract, CalculatorValueKind.Duration,
                CalculatorValueKind.Duration) =>
                Combined(left, right, node.Operator == BinaryOperator.Subtract ? -1 : 1),
            (BinaryOperator.Multiply, CalculatorValueKind.Duration, CalculatorValueKind.Number) =>
                Scaled(left, right.Number, node.Position),
            (BinaryOperator.Multiply, CalculatorValueKind.Number, CalculatorValueKind.Duration) =>
                Scaled(right, left.Number, node.Position),
            (BinaryOperator.Divide, CalculatorValueKind.Duration, CalculatorValueKind.Number) =>
                Scaled(left, Calculate(node.Position, () => 1 / right.Number), node.Position),
            _ => throw new ExpressionException(
                $"Can't {Verb(node.Operator)} {Article(leftKind)} and {Article(rightKind)}",
                node.Position),
        };
    }

    // A percentage, maybe with signs before it (-10%, - -10%), and whether they make it negative
    private static (PercentNode Percent, int Sign)? SignedPercent(ExpressionNode node) => node switch
    {
        PercentNode percent => (percent, 1),
        UnaryNode unary when SignedPercent(unary.Operand) is (PercentNode percent, int sign) =>
            (percent, unary.Operator == UnaryOperator.Negate ? -sign : sign),
        _ => null,
    };

    // A length of time in seconds, to move a time by: its days as 24 hours; a month has no fixed length
    private static decimal SecondsOf(CalculatorValue duration, int position) => duration.Months == 0
        ? Calculate(position, () => (duration.Days * 86400) + duration.Seconds)
        : throw new ExpressionException("A time moves by days, hours, minutes and seconds, not months", position);

    /// <summary>The date moved by a length of time, or a number of days: its months first, then its days.</summary>
    private static CalculatorValue Moved(DateOnly date, CalculatorValue by, int sign, int position)
    {
        decimal months = by.Kind == CalculatorValueKind.Duration ? by.Months : 0;
        decimal days = by.Kind == CalculatorValueKind.Duration ? by.Days : by.Number;

        if (months != decimal.Truncate(months) || days != decimal.Truncate(days) || by.Seconds != 0)
        {
            throw new ExpressionException("A date moves by whole days and whole months", position);
        }

        try
        {
            return CalculatorValue.FromDate(date.AddMonths((int)months * sign).AddDays((int)days * sign));
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or OverflowException)
        {
            throw new ExpressionException("The date is out of range", position);
        }
    }

    private static CalculatorValue Combined(CalculatorValue left, CalculatorValue right, int sign) =>
        CalculatorValue.FromDuration(
            left.Months + (sign * right.Months),
            left.Days + (sign * right.Days),
            left.Seconds + (sign * right.Seconds));

    private static CalculatorValue Scaled(CalculatorValue duration, decimal by, int position) =>
        CalculatorValue.FromDuration(
            Calculate(position, () => duration.Months * by),
            Calculate(position, () => duration.Days * by),
            Calculate(position, () => duration.Seconds * by));

    private static string Verb(BinaryOperator op) => op switch
    {
        BinaryOperator.Add => "add",
        BinaryOperator.Subtract => "subtract",
        BinaryOperator.Multiply => "multiply",
        BinaryOperator.Divide => "divide",
        BinaryOperator.Modulo => "take the remainder of",
        _ => "raise",
    };

    private static string Article(CalculatorValueKind kind) => kind switch
    {
        CalculatorValueKind.Date => "a date",
        CalculatorValueKind.Duration => "a length of time",
        CalculatorValueKind.Text => "a text",
        CalculatorValueKind.Time => "a time",
        _ => "a number",
    };

    private CalculatorValue EvaluateConversion(
        ConversionNode node,
        IReadOnlyDictionary<string, CalculatorValue> names,
        DateOnly today)
    {
        UnitDefinition to = UnitTable.Find(node.To, node.ToPosition);

        if (node.From is null)
        {
            return EvaluateDurationConversion(node, to, Evaluate(node.Value, names, today));
        }

        UnitDefinition from = UnitTable.Find(node.From, node.FromPosition);

        if (from.Group != to.Group)
        {
            throw new ExpressionException($"Can't convert {from.Symbol} to {to.Symbol}", node.Position);
        }

        decimal value = NumberOf(Evaluate(node.Value, names, today), node.Value.Position);

        return CalculatorValue.FromNumber(Calculate(
            node.Position,
            () => DecimalMath.RoundToSignificantDigits(to.FromBase(from.ToBase(value)), ConversionSignificantDigits)));
    }

    // A length of time to a unit of time: 2 h + 30 min to min is 150 min. Without a unit before 'to', there's no other
    private static CalculatorValue EvaluateDurationConversion(
        ConversionNode node,
        UnitDefinition to,
        CalculatorValue value)
    {
        if (value.Kind != CalculatorValueKind.Duration)
        {
            throw new ExpressionException("Expected a unit before 'to'", node.Position);
        }

        if (to.Group != UnitGroup.Time)
        {
            throw new ExpressionException($"Can't convert a length of time to {to.Symbol}", node.ToPosition);
        }

        if (value.Months != 0)
        {
            throw new ExpressionException("A month has no fixed length: convert days, hours or minutes", node.Position);
        }

        return CalculatorValue.FromNumber(Calculate(
            node.Position,
            () => DecimalMath.RoundToSignificantDigits(
                to.FromBase((value.Days * 86400) + value.Seconds),
                ConversionSignificantDigits)));
    }

    private CalculatorValue EvaluateFunctionCall(
        FunctionCallNode node,
        IReadOnlyDictionary<string, CalculatorValue> names,
        DateOnly today)
    {
        if (BuiltIns.TextFunctions.Contains(node.Name))
        {
            return EvaluateTextFunction(node, names, today);
        }

        if (!BuiltIns.Functions.TryGetValue(node.Name, out FunctionDefinition? function))
        {
            throw new ExpressionException($"Unknown function '{node.Name}'", node.Position);
        }

        if (!function.AcceptsArgumentCount(node.Arguments.Count))
        {
            throw new ExpressionException(
                $"Function '{function.Name}' expects {function.DescribeArgumentCount()}",
                node.Position);
        }

        List<FunctionArgument> arguments =
            [.. node.Arguments.Select(argument => EvaluateArgument(argument, names, today))];

        return CalculatorValue.FromNumber(Calculate(node.Position, () => function.Invoke(arguments)));
    }

    /// <summary>
    ///     The functions of texts, and of the clock: ipconfig(), the computer's addresses; guid(), a new GUID; md5,
    ///     sha1 and sha256 of a text; base64 and base64decode; hex and bin, of a number to a text and back; unix(), a
    ///     Unix time to a date and back; cron(), a cron expression in words.
    /// </summary>
    private CalculatorValue EvaluateTextFunction(
        FunctionCallNode node,
        IReadOnlyDictionary<string, CalculatorValue> names,
        DateOnly today)
    {
        string name = node.Name.ToLowerInvariant();

        switch (name)
        {
            case BuiltIns.IpConfig:
                ExpectArguments(node, 0, 0);

                return CalculatorValue.FromText(NetworkConfigText.Of(_network.Read()));

            case BuiltIns.Guid:
                ExpectArguments(node, 0, 0);

                return CalculatorValue.FromText(System.Guid.NewGuid().ToString("D"));

            case BuiltIns.Base64ToPdf:
                throw new ExpressionException(
                    "base64topdf() goes alone on its line: it gives a PDF to save, not a value",
                    node.Position);

            case BuiltIns.Unix when node.Arguments.Count == 0:
                return CalculatorValue.FromNumber(UnixTime.SecondsOf(_clock.GetUtcNow()));

            case BuiltIns.Workdays:
                ExpectArguments(node, 2, 2);

                return CalculatorValue.FromNumber(BuiltIns.WorkdaysBetween(
                    DateOf(Evaluate(node.Arguments[0], names, today), node.Arguments[0].Position),
                    DateOf(Evaluate(node.Arguments[1], names, today), node.Arguments[1].Position)));
        }

        ExpectArguments(node, 1, 1);
        ExpressionNode argument = node.Arguments[0];
        CalculatorValue value = ValueOf(argument, names, today);
        int position = argument.Position;

        return name switch
        {
            BuiltIns.Md5 or BuiltIns.Sha1 or BuiltIns.Sha256 =>
                CalculatorValue.FromText(Encodings.Hash(name, TextOf(value, position))),
            BuiltIns.Base64 => CalculatorValue.FromText(Encodings.ToBase64(TextOf(value, position))),
            BuiltIns.Base64Decode =>
                CalculatorValue.FromText(Run(position, () => Encodings.TextFromBase64(TextOf(value, position)))),
            BuiltIns.Hex or BuiltIns.Bin => InBase(value, name == BuiltIns.Hex ? 16 : 2, position),
            BuiltIns.Unix => FromUnix(value, position),
            _ => CalculatorValue.FromText(Run(position, () =>
                CronText.Explain(
                    CronSchedule.Parse(TextOf(value, position)),
                    _clock.GetUtcNow(),
                    _clock.LocalTimeZone))),
        };
    }

    // A number to a text in the base, a text in the base to a number
    private static CalculatorValue InBase(CalculatorValue value, int toBase, int position) => value.Kind switch
    {
        CalculatorValueKind.Text =>
            CalculatorValue.FromNumber(Run(position, () => Encodings.FromBase(value.Text, toBase))),
        CalculatorValueKind.Number =>
            CalculatorValue.FromText(Run(position, () => Encodings.ToBase(value.Number, toBase))),
        _ => throw new ExpressionException("Expected a number, or a text such as \"FF\"", position),
    };

    // A number of seconds to a date and time; a date, or a text with a date and time, to the number
    private CalculatorValue FromUnix(CalculatorValue value, int position) => value.Kind switch
    {
        CalculatorValueKind.Number =>
            CalculatorValue.FromText(Run(position, () => UnixTime.Describe(value.Number, _clock.LocalTimeZone))),
        CalculatorValueKind.Date => CalculatorValue.FromNumber(UnixTime.SecondsOf(value.Date)),
        CalculatorValueKind.Text => CalculatorValue.FromNumber(Run(position, () => UnixTime.SecondsOf(value.Text))),
        _ => throw new ExpressionException("Expected a number of seconds, a date or a text with a date", position),
    };

    private static void ExpectArguments(FunctionCallNode node, int min, int max)
    {
        int count = node.Arguments.Count;

        if (count >= min && count <= max)
        {
            return;
        }

        string expected = max == 0 ? "no arguments" : min == max ? $"{min} argument{(min == 1 ? string.Empty : "s")}"
            : $"{min} to {max} arguments";

        throw new ExpressionException($"Function '{node.Name}' expects {expected}", node.Position);
    }

    // A text written in quotes, or any value, such as a name keeping a text
    private CalculatorValue ValueOf(
        ExpressionNode node,
        IReadOnlyDictionary<string, CalculatorValue> names,
        DateOnly today) =>
        node is StringNode text ? CalculatorValue.FromText(text.Value) : Evaluate(node, names, today);

    private static DateOnly DateOf(CalculatorValue value, int position) => value.Kind == CalculatorValueKind.Date
        ? value.Date
        : throw new ExpressionException("Expected a date, as 2026-12-25 or today", position);

    private static string TextOf(CalculatorValue value, int position) => value.Kind == CalculatorValueKind.Text
        ? value.Text
        : throw new ExpressionException("Expected a text, in quotes: \"abc\"", position);

    // Reports what can't be done at the argument
    private static T Run<T>(int position, Func<T> operation)
    {
        try
        {
            return operation();
        }
        catch (ArithmeticException ex)
        {
            throw new ExpressionException(ex.Message, position);
        }
    }

    private FunctionArgument EvaluateArgument(
        ExpressionNode node,
        IReadOnlyDictionary<string, CalculatorValue> names,
        DateOnly today) => node is StringNode text
        ? new FunctionArgument(text.Value, text.Position)
        : new FunctionArgument(NumberOf(Evaluate(node, names, today), node.Position), node.Position);

    /// <summary>
    ///     Runs an operation and reports arithmetic errors at the given position.
    /// </summary>
    private static decimal Calculate(int position, Func<decimal> operation)
    {
        try
        {
            return operation();
        }
        catch (DivideByZeroException)
        {
            throw new ExpressionException("Division by zero", position);
        }
        catch (OverflowException)
        {
            throw new ExpressionException("Number is too large", position);
        }
        catch (ArithmeticException ex)
        {
            throw new ExpressionException(ex.Message, position);
        }
    }
}
