using CincoVertice.Common.Application.Scripting.Ast;
using CincoVertice.Common.Application.Scripting.Functions;

namespace CincoVertice.Common.Application.Scripting;

/// <summary>
///     Runs the statements built by <see cref="ScriptParser"/>. Variable and function names are case-insensitive.
///     <para>+ adds numbers, and joins texts when either side is a text: "Hi " + 2 is "Hi 2". == and != compare any
///     values (a text never equals a number); &lt; &lt;= &gt; &gt;= compare two numbers or two texts. Conditions,
///     and, or and not need true or false.</para>
///     <para>A function of the script has variables of its own, its parameters and what it assigns, and reads the
///     script's; for goes through a list read once, so a script always ends.</para>
/// </summary>
public class ScriptInterpreter
{
    private readonly IReadOnlyDictionary<string, ScriptFunction> _functions;
    private readonly IReadOnlyDictionary<string, string> _renamed;
    // Deeper is a function that calls itself without end
    private const int MaxCallDepth = 100;

    private readonly Dictionary<string, object> _variables = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ScriptFunctionDefinition> _scriptFunctions =
        new(StringComparer.OrdinalIgnoreCase);

    // The variables of the function running, null at the top of the script: a function reads the script's too
    private Dictionary<string, object>? _locals;
    private int _callDepth;

    // The included script whose lines run now, or null for the script that runs
    private string? _source;

    /// <param name="functions">The functions scripts can call, by name.</param>
    /// <param name="renamed">Old function names and what replaced them, for error hints; none by default.</param>
    public ScriptInterpreter(
        IReadOnlyDictionary<string, ScriptFunction> functions,
        IReadOnlyDictionary<string, string>? renamed = null)
    {
        _functions = functions;
        _renamed = renamed ?? new Dictionary<string, string>();
    }

    /// <summary>
    ///     Runs the statements in order. stop(), or cancelling ask(), ends the script early without an error.
    /// </summary>
    /// <exception cref="ScriptException">A run-time error, such as an unknown variable or a wrong type.</exception>
    public async Task RunAsync(IReadOnlyList<Statement> statements)
    {
        Define(statements, null);

        try
        {
            await ExecuteBlockAsync(statements);
        }
        catch (ScriptStopException)
        {
            // Ended on purpose
        }
    }

    /// <summary>
    ///     Runs the statements of an included script with this script's variables, so each sees what the other sets,
    ///     and keeps its functions for this script to call. A stop() in them ends the whole script.
    /// </summary>
    /// <param name="source">The included script's name, for errors in its functions when this script calls them.</param>
    public async Task RunIncludedAsync(IReadOnlyList<Statement> statements, string source)
    {
        Define(statements, source);
        string? includer = _source;
        _source = source;

        try
        {
            await ExecuteBlockAsync(statements);
        }
        finally
        {
            _source = includer;
        }
    }

    /// <summary>
    ///     The script's functions, known before it runs, so a call can come before the function. Including a script
    ///     again defines its functions again.
    /// </summary>
    /// <param name="source">The included script they're in, or null for the script that runs.</param>
    private void Define(IReadOnlyList<Statement> statements, string? source)
    {
        HashSet<string> defined = new(StringComparer.OrdinalIgnoreCase);

        foreach (FunctionStatement function in statements.OfType<FunctionStatement>())
        {
            if (_functions.ContainsKey(function.Name))
            {
                throw new ScriptException(
                    $"{function.Name}() is a built-in function: give yours another name",
                    function.Line,
                    function.Column);
            }

            if (_scriptFunctions.TryGetValue(function.Name, out ScriptFunctionDefinition? other)
                && (!defined.Add(function.Name) || other.Source != source))
            {
                string where = other.Source is null ? string.Empty : $" in {other.Source},";

                throw new ScriptException(
                    $"There is already a function {other.Function.Name}(),{where} on line {other.Function.Line}",
                    function.Line,
                    function.Column);
            }

            defined.Add(function.Name);
            _scriptFunctions[function.Name] = new ScriptFunctionDefinition(function, source);
        }
    }

    /// <returns>The return, break or continue that left them, or null when they ran to their end.</returns>
    private async Task<Jump?> ExecuteBlockAsync(IReadOnlyList<Statement> statements)
    {
        foreach (var statement in statements)
        {
            if (await ExecuteAsync(statement) is Jump jump)
            {
                return jump;
            }
        }

        return null;
    }

    private async Task<Jump?> ExecuteAsync(Statement statement)
    {
        switch (statement)
        {
            case AssignmentStatement assignment:
                object value = await EvaluateAsync(assignment.Value);

                if (value == ScriptValue.Nothing)
                {
                    throw new ScriptException(
                        $"{((CallExpression)assignment.Value).Name}() returns no value to store",
                        assignment.Value.Line,
                        assignment.Value.Column);
                }

                SetVariable(assignment.Name, value);
                break;

            case CallStatement call:
                await EvaluateAsync(call.Call);
                break;

            case IfStatement ifStatement:
                return await ExecuteIfAsync(ifStatement);

            case ForStatement forStatement:
                return await ExecuteForAsync(forStatement);

            case FunctionStatement:
                // Defined before the script ran
                break;

            case ReturnStatement returnStatement:
                return new Returned(returnStatement.Value is null
                    ? ScriptValue.Nothing
                    : await EvaluateAsync(returnStatement.Value));

            case BreakStatement:
                return LoopJump.Break;

            case ContinueStatement:
                return LoopJump.Continue;

            default:
                throw new ArgumentException($"Unknown statement '{statement.GetType().Name}'", nameof(statement));
        }

        return null;
    }

    private async Task<Jump?> ExecuteIfAsync(IfStatement ifStatement)
    {
        foreach (var branch in ifStatement.Branches)
        {
            if (await EvaluateConditionAsync(branch.Condition, "The condition"))
            {
                return await ExecuteBlockAsync(branch.Body);
            }
        }

        return await ExecuteBlockAsync(ifStatement.Else);
    }

    /// <summary>The list is read once, at the start, so the loop always ends; break ends it, continue goes on.</summary>
    private async Task<Jump?> ExecuteForAsync(ForStatement forStatement)
    {
        object value = await EvaluateOperandAsync(forStatement.List);

        if (value is not IReadOnlyList<object> list)
        {
            throw new ScriptException(
                $"'for' goes through a list, not {ScriptValue.Describe(value)}",
                forStatement.List.Line,
                forStatement.List.Column);
        }

        foreach (object item in list)
        {
            SetVariable(forStatement.Variable, item);

            Jump? jump = await ExecuteBlockAsync(forStatement.Body);

            if (jump == LoopJump.Break)
            {
                break;
            }

            if (jump is Returned)
            {
                return jump;
            }
        }

        return null;
    }

    private void SetVariable(string name, object value) => (_locals ?? _variables)[name] = value;

    /// <summary>
    ///     A function of the script: its parameters and what it assigns are its own variables, gone when it returns;
    ///     it reads the script's variables, but assigning one gives the function a variable of its own.
    /// </summary>
    private async Task<object> CallScriptFunctionAsync(ScriptFunctionDefinition definition, CallExpression call)
    {
        FunctionStatement function = definition.Function;
        if (call.Arguments.Count != function.Parameters.Count)
        {
            string takes = function.Parameters.Count switch
            {
                0 => "no arguments",
                1 => "1 argument",
                _ => $"{function.Parameters.Count} arguments",
            };

            throw new ScriptException(
                $"{function.Name}() takes {takes}, not {call.Arguments.Count}",
                call.Line,
                call.Column);
        }

        if (_callDepth == MaxCallDepth)
        {
            throw new ScriptException(
                $"Functions call each other more than {MaxCallDepth} levels deep: does {function.Name}() call itself "
                + "without end?",
                call.Line,
                call.Column);
        }

        Dictionary<string, object> locals = new(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < function.Parameters.Count; i++)
        {
            locals[function.Parameters[i]] = await EvaluateOperandAsync(call.Arguments[i]);
        }

        Dictionary<string, object>? caller = _locals;
        string? callerSource = _source;
        _locals = locals;
        _source = definition.Source;
        _callDepth++;

        try
        {
            // A break or continue never leaves a function: the parser puts them only in a for of it
            return (await ExecuteBlockAsync(function.Body) as Returned)?.Value ?? ScriptValue.Nothing;
        }
        catch (ScriptException ex) when (definition.Source is string source && source != callerSource)
        {
            // Its lines are the included script's: said at the call, as script.include says its errors
            throw new ScriptException(
                $"{function.Name}(): in {source}, line {ex.Line}, column {ex.Column}: {ex.Message}",
                call.Line,
                call.Column);
        }
        finally
        {
            _callDepth--;
            _locals = caller;
            _source = callerSource;
        }
    }

    /// <summary>What leaves the blocks it's in before their end: a return, a break or a continue.</summary>
    private abstract record Jump;

    /// <summary>What a return gave: a value, or <see cref="ScriptValue.Nothing"/>.</summary>
    private sealed record Returned(object Value) : Jump;

    /// <summary>break, out of its for; continue, to its next item.</summary>
    private sealed record LoopJump(bool IsBreak) : Jump
    {
        public static readonly LoopJump Break = new(true);
        public static readonly LoopJump Continue = new(false);
    }

    /// <summary>A function of the script, and the included script it's in, or null for the script that runs.</summary>
    private sealed record ScriptFunctionDefinition(FunctionStatement Function, string? Source);

    private async Task<object> EvaluateAsync(Expression expression)
    {
        object value = expression switch
        {
            NumberExpression number => number.Value,
            TextExpression text => text.Value,
            BooleanExpression boolean => boolean.Value,
            VariableExpression variable => GetVariable(variable),
            UnaryExpression unary => await EvaluateUnaryAsync(unary),
            BinaryExpression binary => await EvaluateBinaryAsync(binary),
            CallExpression call => await CallAsync(call),
            ListExpression list => await EvaluateListAsync(list),
            MapExpression map => await EvaluateMapAsync(map),
            IndexExpression index => await EvaluateIndexAsync(index),
            _ => throw new ArgumentException($"Unknown expression '{expression.GetType().Name}'", nameof(expression))
        };

        return value;
    }

    /// <summary>
    ///     Evaluates an operand, which must have a value: say("x") + 1 is an error.
    /// </summary>
    private async Task<object> EvaluateOperandAsync(Expression expression)
    {
        object value = await EvaluateAsync(expression);

        if (value == ScriptValue.Nothing)
        {
            throw new ScriptException(
                $"{((CallExpression)expression).Name}() returns no value to use",
                expression.Line,
                expression.Column);
        }

        return value;
    }

    private async Task<bool> EvaluateConditionAsync(Expression expression, string what)
    {
        object value = await EvaluateOperandAsync(expression);

        return value as bool? ?? throw new ScriptException(
            $"{what} must be true or false, not {ScriptValue.Describe(value)}",
            expression.Line,
            expression.Column);
    }

    private async Task<object> EvaluateListAsync(ListExpression list)
    {
        List<object> items = [];

        foreach (var item in list.Items)
        {
            items.Add(await EvaluateOperandAsync(item));
        }

        return items.AsReadOnly();
    }

    /// <summary>
    ///     list[index], where the first item is 1.
    /// </summary>
    /// <summary>{name: value, ...}: each name a text, once.</summary>
    private async Task<object> EvaluateMapAsync(MapExpression map)
    {
        Dictionary<string, object> values = new(StringComparer.OrdinalIgnoreCase);

        foreach (MapEntry entry in map.Entries)
        {
            if (await EvaluateOperandAsync(entry.Name) is not string name)
            {
                throw new ScriptException(
                    "A map's names are texts, in quotes: {\"name\": \"Ann\"}",
                    entry.Name.Line,
                    entry.Name.Column);
            }

            if (!values.TryAdd(name, await EvaluateOperandAsync(entry.Value)))
            {
                throw new ScriptException(
                    $"The map has '{name}' twice: names are matched ignoring case",
                    entry.Name.Line,
                    entry.Name.Column);
            }
        }

        return values.AsReadOnly();
    }

    /// <summary>map[name]: its value; a name it doesn't have is an error, which map.get avoids.</summary>
    private static object MapItem(IReadOnlyDictionary<string, object> map, object name, IndexExpression index)
    {
        if (name is not string text)
        {
            throw new ScriptException(
                $"A map's names are texts, not {ScriptValue.Describe(name)}",
                index.Index.Line,
                index.Index.Column);
        }

        if (map.TryGetValue(text, out object? value))
        {
            return value;
        }

        string names = map.Count == 0 ? "it has none" : $"it has {string.Join(", ", map.Keys)}";

        throw new ScriptException(
            $"The map has no '{text}': {names}; map.get(m, name, value) gives a value then",
            index.Index.Line,
            index.Index.Column);
    }

    private async Task<object> EvaluateIndexAsync(IndexExpression index)
    {
        object target = await EvaluateOperandAsync(index.List);
        object position = await EvaluateOperandAsync(index.Index);

        if (target is IReadOnlyDictionary<string, object> map)
        {
            return MapItem(map, position, index);
        }

        if (target is not IReadOnlyList<object> list)
        {
            throw new ScriptException(
                $"Only a list or a map has items to pick with [ ], not {ScriptValue.Describe(target)}",
                index.Line,
                index.Column);
        }

        if (position is not decimal number || number != decimal.Truncate(number))
        {
            throw new ScriptException(
                $"The position in [ ] must be a whole number, not {ScriptValue.ToText(position)}",
                index.Index.Line,
                index.Index.Column);
        }

        if (number < 1 || number > list.Count)
        {
            string items = list.Count == 1 ? "1 item" : $"{list.Count} items";

            throw new ScriptException(
                $"There is no item {ScriptValue.ToText(number)}: the list has {items}, and the first is 1",
                index.Index.Line,
                index.Index.Column);
        }

        return list[(int)number - 1];
    }

    private object GetVariable(VariableExpression variable)
    {
        if (_locals is not null && _locals.TryGetValue(variable.Name, out object? local))
        {
            return local;
        }

        if (_variables.TryGetValue(variable.Name, out object? value))
        {
            return value;
        }

        string hint = string.Empty;

        if (_functions.ContainsKey(variable.Name) || _scriptFunctions.ContainsKey(variable.Name))
        {
            hint = $": to call the function, write {variable.Name}()";
        }
        else if (_renamed.TryGetValue(variable.Name, out string? newName))
        {
            hint = $": the function {variable.Name}() is now {newName}";
        }

        throw new ScriptException($"Unknown variable '{variable.Name}'{hint}", variable.Line, variable.Column);
    }

    /// <summary>
    ///     Why a function name is unknown: an old name and its replacement, or the functions of its module.
    /// </summary>
    private string UnknownFunctionHint(string name)
    {
        if (_renamed.TryGetValue(name, out string? newName))
        {
            return $": it is now {newName}";
        }

        int dot = name.LastIndexOf('.');

        if (dot < 0)
        {
            return string.Empty;
        }

        string module = name[..(dot + 1)];
        List<string> moduleFunctions =
        [
            .. _functions.Keys
                .Where(key => key.StartsWith(module, StringComparison.OrdinalIgnoreCase))
                .Select(key => key[module.Length..])
                .Order(StringComparer.Ordinal)
        ];

        return moduleFunctions.Count > 0
            ? $": {name[..dot]} has {string.Join(", ", moduleFunctions)}"
            : $": there is no module '{name[..dot]}'";
    }

    private async Task<object> EvaluateUnaryAsync(UnaryExpression unary)
    {
        if (unary.Operator == UnaryOperator.Not)
        {
            return !await EvaluateConditionAsync(unary.Operand, "The value after 'not'");
        }

        object operand = await EvaluateOperandAsync(unary.Operand);

        return operand as decimal? is decimal number
            ? -number
            : throw new ScriptException(
                $"'-' needs a number, not {ScriptValue.Describe(operand)}", unary.Line, unary.Column);
    }

    private async Task<object> EvaluateBinaryAsync(BinaryExpression binary)
    {
        // and / or stop as soon as the result is known
        if (binary.Operator is BinaryOperator.And or BinaryOperator.Or)
        {
            string name = binary.Operator == BinaryOperator.And ? "'and'" : "'or'";
            bool left = await EvaluateConditionAsync(binary.Left, $"The value before {name}");

            if (left == (binary.Operator == BinaryOperator.Or))
            {
                return left;
            }

            return await EvaluateConditionAsync(binary.Right, $"The value after {name}");
        }

        object leftValue = await EvaluateOperandAsync(binary.Left);
        object rightValue = await EvaluateOperandAsync(binary.Right);

        try
        {
            return Calculate(binary, leftValue, rightValue);
        }
        catch (OverflowException)
        {
            throw new ScriptException("The number is too large", binary.Line, binary.Column);
        }
    }

    private static object Calculate(BinaryExpression binary, object left, object right)
    {
        bool isAdd = binary.Operator == BinaryOperator.Add;

        if (isAdd && left is IReadOnlyList<object> leftList && right is IReadOnlyList<object> rightList)
        {
            return (IReadOnlyList<object>)[.. leftList, .. rightList];
        }

        // Both maps' names, the right one's value for a name in both
        if (isAdd && left is IReadOnlyDictionary<string, object> leftMap
            && right is IReadOnlyDictionary<string, object> rightMap)
        {
            return ScriptValue.Map([.. leftMap, .. rightMap]);
        }

        switch (binary.Operator)
        {
            case BinaryOperator.Add when left is string || right is string:
                return ScriptValue.ToText(left) + ScriptValue.ToText(right);

            case BinaryOperator.Equal:
                return ScriptValue.AreEqual(left, right);

            case BinaryOperator.NotEqual:
                return !ScriptValue.AreEqual(left, right);
        }

        if (binary.Operator is BinaryOperator.Less or BinaryOperator.LessOrEqual or BinaryOperator.Greater
            or BinaryOperator.GreaterOrEqual)
        {
            return CompareOrder(binary, Compare(binary, left, right));
        }

        if (left is not decimal a || right is not decimal b)
        {
            string wrongType = ScriptValue.Describe(left is decimal ? right : left);

            throw new ScriptException(
                $"'{Symbol(binary.Operator)}' needs numbers, not {wrongType}",
                binary.Line,
                binary.Column);
        }

        if (b == 0 && binary.Operator is BinaryOperator.Divide or BinaryOperator.Modulo)
        {
            throw new ScriptException("Division by zero", binary.Line, binary.Column);
        }

        return binary.Operator switch
        {
            BinaryOperator.Add => a + b,
            BinaryOperator.Subtract => a - b,
            BinaryOperator.Multiply => a * b,
            BinaryOperator.Divide => a / b,
            BinaryOperator.Modulo => a % b,
            _ => throw new ArgumentOutOfRangeException(nameof(binary), binary.Operator, null)
        };
    }

    private static int Compare(BinaryExpression binary, object left, object right)
    {
        if (left is decimal leftNumber && right is decimal rightNumber)
        {
            return leftNumber.CompareTo(rightNumber);
        }

        if (left is string leftText && right is string rightText)
        {
            return string.CompareOrdinal(leftText, rightText);
        }

        throw new ScriptException(
            $"'{Symbol(binary.Operator)}' compares two numbers or two texts, not {ScriptValue.Describe(left)} "
            + $"and {ScriptValue.Describe(right)}",
            binary.Line,
            binary.Column);
    }

    private static bool CompareOrder(BinaryExpression binary, int comparison) => binary.Operator switch
    {
        BinaryOperator.Less => comparison < 0,
        BinaryOperator.LessOrEqual => comparison <= 0,
        BinaryOperator.Greater => comparison > 0,
        _ => comparison >= 0
    };

    private static string Symbol(BinaryOperator op) => op switch
    {
        BinaryOperator.Add => "+",
        BinaryOperator.Subtract => "-",
        BinaryOperator.Multiply => "*",
        BinaryOperator.Divide => "/",
        BinaryOperator.Modulo => "%",
        BinaryOperator.Less => "<",
        BinaryOperator.LessOrEqual => "<=",
        BinaryOperator.Greater => ">",
        _ => ">="
    };

    private async Task<object> CallAsync(CallExpression call)
    {
        if (_scriptFunctions.TryGetValue(call.Name, out ScriptFunctionDefinition? scriptFunction))
        {
            return await CallScriptFunctionAsync(scriptFunction, call);
        }

        if (!_functions.TryGetValue(call.Name, out var function))
        {
            throw new ScriptException(
                $"Unknown function '{call.Name}'{UnknownFunctionHint(call.Name)}", call.Line, call.Column);
        }

        if (!function.AcceptsArgumentCount(call.Arguments.Count))
        {
            throw new ScriptException(
                $"{function.Name}() takes {function.DescribeArgumentCount()}, not {call.Arguments.Count}",
                call.Line,
                call.Column);
        }

        List<object> values = [];

        foreach (var argument in call.Arguments)
        {
            values.Add(await EvaluateOperandAsync(argument));
        }

        try
        {
            return await function.Invoke(new ScriptArguments(values, function.Name, call.Line, call.Column));
        }
        catch (Exception ex) when (ex is not (ScriptException or ScriptStopException))
        {
            // E.g. open() of a file that does not exist
            throw new ScriptException($"{function.Name}(): {ex.Message}", call.Line, call.Column);
        }
    }
}
