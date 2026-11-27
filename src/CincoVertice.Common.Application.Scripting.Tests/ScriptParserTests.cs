using CincoVertice.Common.Application.Scripting.Ast;
using Xunit;

namespace CincoVertice.Common.Application.Scripting.Tests;

public class ScriptParserTests
{
    private static IReadOnlyList<Statement> Parse(string source) =>
        new ScriptParser().Parse(ScriptLexer.Tokenize(source));

    [Theory]
    [InlineData("x = 1 + 2 * 3", "x = Add(1, Multiply(2, 3))")]
    [InlineData("x = (1 + 2) * 3", "x = Multiply(Add(1, 2), 3)")]
    [InlineData("x = 1 - 2 - 3", "x = Subtract(Subtract(1, 2), 3)")]
    [InlineData("x = 8 / 4 % 3", "x = Modulo(Divide(8, 4), 3)")]
    [InlineData("x = -2 + 5", "x = Add(Negate(2), 5)")]
    [InlineData("x = --2", "x = Negate(Negate(2))")]
    [InlineData("x = 1 + 2 < 4", "x = Less(Add(1, 2), 4)")]
    [InlineData("x = a or b and c", "x = Or(a, And(b, c))")]
    [InlineData("x = not a == b", "x = Not(Equal(a, b))")]
    [InlineData("x = not not a and b", "x = And(Not(Not(a)), b)")]
    [InlineData("x = a == b or c != d", "x = Or(Equal(a, b), NotEqual(c, d))")]
    public void Parse_FollowsPrecedence(string source, string expected)
    {
        Assert.Equal(expected, AstPrinter.Print(Parse(source)));
    }

    [Theory]
    [InlineData("x = \"a\"", "x = \"a\"")]
    [InlineData("x = true", "x = true")]
    [InlineData("x = 2.50", "x = 2.50")]
    [InlineData("x = [1, \"a\", [true]]", "x = [1, \"a\", [true]]")]
    [InlineData("x = []", "x = []")]
    [InlineData("x = list[1][2]", "x = Index(Index(list, 1), 2)")]
    [InlineData("x = f(1)[2]", "x = Index(f(1), 2)")]
    [InlineData("x = [1, 2][1 + 1]", "x = Index([1, 2], Add(1, 1))")]
    [InlineData("x = clipboard.gettext()", "x = clipboard.gettext()")]
    [InlineData("say(text.upper(name), 2)", "say(text.upper(name), 2)")]
    [InlineData("x = 1\ny = x", "x = 1; y = x")]
    public void Parse_ReadsValuesCallsListsAndIndexes(string source, string expected)
    {
        Assert.Equal(expected, AstPrinter.Print(Parse(source)));
    }

    [Fact]
    public void Parse_ReadsIfWithElseifAndElse()
    {
        // Arrange
        string source =
            "if x < 10\n"
            + "    say(\"small\")\n"
            + "elseif x < 20\n"
            + "    say(\"medium\")\n"
            + "    y = 2\n"
            + "else\n"
            + "    if z\n"
            + "    end\n"
            + "end";

        // Act
        string printed = AstPrinter.Print(Parse(source));

        // Assert
        Assert.Equal(
            "if Less(x, 10) { say(\"small\") } elseif Less(x, 20) { say(\"medium\"); y = 2 } else { if z {  } }",
            printed);
    }

    [Fact]
    public void Parse_KeepsTheLineAndColumnOfEachNode()
    {
        // Act
        var assignment = (AssignmentStatement)Parse("\n  x = a + f(b)")[0];

        // Assert
        var sum = (BinaryExpression)assignment.Value;
        var call = (CallExpression)sum.Right;
        Assert.Equal((2, 3), (assignment.Line, assignment.Column));
        Assert.Equal((2, 9), (sum.Line, sum.Column));
        Assert.Equal((2, 11), (call.Line, call.Column));
        Assert.Equal((2, 13), (call.Arguments[0].Line, call.Arguments[0].Column));
    }

    [Theory]
    [InlineData("for w in ws\n    window.minimize(w)\nend", "for w in ws { window.minimize(w) }")]
    [InlineData("for n in [1, 2]\nend", "for n in [1, 2] {  }")]
    [InlineData(
        "for a in xs\n    for b in ys\n        say(a + b)\n    end\nend",
        "for a in xs { for b in ys { say(Add(a, b)) } }")]
    [InlineData(
        "function add(a, b)\n    return a + b\nend\nx = add(1, 2)",
        "function add(a, b) { return Add(a, b) }; x = add(1, 2)")]
    [InlineData("function hello()\n    say(\"hi\")\n    return\nend", "function hello() { say(\"hi\"); return }")]
    [InlineData(
        "function first(xs)\n    for x in xs\n        if x > 0\n            return x\n        end\n    end\n    return 0\nend",
        "function first(xs) { for x in xs { if Greater(x, 0) { return x } }; return 0 }")]
    public void Parse_ReadsForFunctionAndReturn(string source, string expected)
    {
        Assert.Equal(expected, AstPrinter.Print(Parse(source)));
    }

    [Theory]
    [InlineData(
        "for x in xs\n    if x == 0\n        continue\n    end\n    break\nend",
        "for x in xs { if Equal(x, 0) { continue }; break }")]
    [InlineData("m = {\"a\": 1, \"b\": [2, 3]}", "m = {\"a\": 1, \"b\": [2, 3]}")]
    [InlineData("m = {}", "m = {}")]
    [InlineData("m = {\n    \"a\": 1,\n    k: x + 1\n}", "m = {\"a\": 1, k: Add(x, 1)}")]
    [InlineData("x = m[\"a\"][1]", "x = Index(Index(m, \"a\"), 1)")]
    public void Parse_ReadsBreakContinueAndMaps(string source, string expected)
    {
        Assert.Equal(expected, AstPrinter.Print(Parse(source)));
    }

    [Theory]
    [InlineData("break", 1, 1, "'break' goes in a for")]
    [InlineData("if true\n    continue\nend", 2, 5, "'continue' goes in a for")]
    [InlineData("for x in xs\nend\nbreak", 3, 1, "'break' goes in a for")]
    [InlineData("for x in xs\n    break 1\nend", 2, 11, "Expected the end of the line")]
    [InlineData("m = {\"a\" 1}", 1, 10, "Expected ':' between a name and its value")]
    [InlineData("m = {\"a\": 1 \"b\": 2}", 1, 13, "Missing ',' or '}' in the map")]
    public void Parse_ReportsBreakAndMapErrorsWithPosition(string source, int line, int column, string message)
    {
        // Act
        var error = Assert.Throws<ScriptException>(() => Parse(source));

        // Assert
        Assert.Equal((line, column), (error.Line, error.Column));
        Assert.Contains(message, error.Message);
    }

    [Theory]
    [InlineData("for w ws\nend", 1, 7, "Expected 'in' after 'for w'")]
    [InlineData("for in ws\nend", 1, 5, "'in' is a word of the language")]
    [InlineData("for my.w in ws\nend", 1, 5, "A for name can't contain '.'")]
    [InlineData("for w in ws\n    say(w)", 2, 11, "Missing 'end' for the 'for' on line 1")]
    [InlineData("x = 1 in ws", 1, 7, "Expected the end of the line, not 'in'")]
    [InlineData("in", 1, 1, "'in' goes in a for")]
    [InlineData("function f(a, a)\nend", 1, 15, "two values named 'a'")]
    [InlineData("function f(a b)\nend", 1, 14, "Missing ',' or ')'")]
    [InlineData("function f\nend", 1, 11, "Expected '(' after 'function f'")]
    [InlineData("function my.f()\nend", 1, 10, "A function name can't contain '.'")]
    [InlineData("function f()\n    say(1)", 2, 11, "Missing 'end' for the 'function' on line 1")]
    [InlineData("if true\n    function f()\n    end\nend", 2, 5, "A function goes at the top of the script")]
    [InlineData("function f()\n    function g()\n    end\nend", 2, 5, "A function goes at the top of the script")]
    [InlineData("return 1", 1, 1, "'return' goes in a function")]
    [InlineData("for x in xs\n    return\nend", 2, 5, "'return' goes in a function")]
    public void Parse_ReportsForAndFunctionErrorsWithPosition(string source, int line, int column, string message)
    {
        // Act
        var error = Assert.Throws<ScriptException>(() => Parse(source));

        // Assert
        Assert.Equal((line, column), (error.Line, error.Column));
        Assert.Contains(message, error.Message);
    }

    [Theory]
    [InlineData("x == 1", 1, 1, "A line must assign")]
    [InlineData("if x = 1\nend", 1, 6, "Use == to compare")]
    [InlineData("if true\n    say(1)", 2, 11, "Missing 'end' for the 'if' on line 1")]
    [InlineData("end", 1, 1, "'end' without an 'if', 'for' or 'function'")]
    [InlineData("say(1, 2", 1, 9, "Missing ')'")]
    [InlineData("x = [1, 2", 1, 10, "Missing ']' to close the list")]
    [InlineData("x = ", 1, 5, "Expected a value")]
    [InlineData("x = 1 < 2 < 3", 1, 11, "two values at a time")]
    [InlineData("if true then\nend", 1, 9, "end of the line")]
    [InlineData("x[1] = 2", 1, 6, "A list's items can't be changed")]
    [InlineData("my.name = 1", 1, 1, "A variable name can't contain '.'")]
    public void Parse_ReportsSyntaxErrorsWithPosition(string source, int line, int column, string message)
    {
        // Act
        var error = Assert.Throws<ScriptException>(() => Parse(source));

        // Assert
        Assert.Equal((line, column), (error.Line, error.Column));
        Assert.Contains(message, error.Message);
    }

    [Fact]
    public void Parse_WhenTokensDontEndWithEndOfScript_Throws()
    {
        Assert.Throws<ArgumentException>(() => new ScriptParser().Parse([]));
    }
}
