using CincoVertice.Common.Application.Scripting.Models;
using Xunit;

namespace CincoVertice.Common.Application.Scripting.Tests;

public class ScriptForAndFunctionTests
{
    private readonly FakeScriptHost _host = new();

    private async Task<List<string>> RunAsync(string script, ScriptRunOptions? options = null)
    {
        await new ScriptEngine().RunAsync(script, _host, options);

        return _host.Calls;
    }

    private async Task<ScriptException> RunWithErrorAsync(string script) =>
        await Assert.ThrowsAsync<ScriptException>(() => new ScriptEngine().RunAsync(script, _host));

    [Fact]
    public async Task For_RunsOncePerItem_InOrder()
    {
        // Act
        var calls = await RunAsync(
            "for name in [\"Ann\", \"Bob\"]\n"
            + "    dialog.message(\"Hi \" + name)\n"
            + "end\n"
            + "for n in []\n"
            + "    dialog.message(\"never\")\n"
            + "end");

        // Assert
        Assert.Equal(["say: Hi Ann", "say: Hi Bob"], calls);
    }

    [Fact]
    public async Task For_GoesThroughAProgramsWindows()
    {
        // Arrange
        _host.NumberedWindows[3] = new FakeWindow("Inbox - Outlook", "outlook");
        _host.NumberedWindows[4] = new FakeWindow("Report.docx - Word", "winword");
        _host.NumberedWindows[5] = new FakeWindow("Meeting - Outlook", "outlook");

        // Act
        var calls = await RunAsync(
            "for w in process.windows(\"outlook\")\n"
            + "    window.minimize(w)\n"
            + "end");

        // Assert
        Assert.Equal(["minimize: 3", "minimize: 5"], calls);
        Assert.Equal(ScriptWindowState.Normal, _host.NumberedWindows[4].State);
    }

    [Fact]
    public async Task For_ReadsTheListOnce_AndKeepsTheLastItemAfter()
    {
        // Act
        var calls = await RunAsync(
            "xs = [1, 2]\n"
            + "for x in xs\n"
            + "    xs = xs + [x]\n"
            + "end\n"
            + "dialog.message(text(xs) + \" \" + text(x))");

        // Assert
        Assert.Equal(["say: [1, 2, 1, 2] 2"], calls);
    }

    [Fact]
    public async Task For_Nested_And_WithIf()
    {
        // Act
        var calls = await RunAsync(
            "for a in [1, 2]\n"
            + "    for b in [10, 20]\n"
            + "        if a * b != 20\n"
            + "            dialog.message(text(a * b))\n"
            + "        end\n"
            + "    end\n"
            + "end");

        // Assert
        Assert.Equal(["say: 10", "say: 40"], calls);
    }

    [Fact]
    public async Task Function_ReturnsAValue_AndCanBeCalledBeforeItIsDefined()
    {
        // Act
        var calls = await RunAsync(
            "dialog.message(text(add(2, 3)))\n"
            + "function Add(a, b)\n"
            + "    return a + b\n"
            + "end\n"
            + "dialog.message(text(ADD(1, 1)))");

        // Assert
        Assert.Equal(["say: 5", "say: 2"], calls);
    }

    [Fact]
    public async Task Function_ReturnInALoop_EndsTheFunction()
    {
        // Act
        var calls = await RunAsync(
            "function firstOver(xs, limit)\n"
            + "    for x in xs\n"
            + "        if x > limit\n"
            + "            return x\n"
            + "        end\n"
            + "    end\n"
            + "    return 0\n"
            + "end\n"
            + "dialog.message(text(firstOver([1, 5, 9], 3)) + \" \" + text(firstOver([1], 3)))");

        // Assert
        Assert.Equal(["say: 5 0"], calls);
    }

    [Fact]
    public async Task Function_HasItsOwnVariables_AndReadsTheScripts()
    {
        // Act
        var calls = await RunAsync(
            "greeting = \"Hello\"\n"
            + "name = \"script\"\n"
            + "function greet(name)\n"
            + "    greeting = greeting + \", \" + name\n"
            + "    dialog.message(greeting)\n"
            + "end\n"
            + "greet(\"Ann\")\n"
            + "dialog.message(greeting + \" \" + name)");

        // Assert
        Assert.Equal(["say: Hello, Ann", "say: Hello script"], calls);
    }

    [Fact]
    public async Task Function_CallsAnother_AndItself()
    {
        // Act
        var calls = await RunAsync(
            "function factorial(n)\n"
            + "    if n <= 1\n"
            + "        return 1\n"
            + "    end\n"
            + "    return n * factorial(n - 1)\n"
            + "end\n"
            + "function say(x)\n"
            + "    dialog.message(text(x))\n"
            + "end\n"
            + "say(factorial(5))");

        // Assert
        Assert.Equal(["say: 120"], calls);
    }

    [Fact]
    public async Task Function_WithoutReturn_GivesNoValue()
    {
        // Act
        var error = await RunWithErrorAsync(
            "function hello()\n"
            + "    dialog.message(\"hi\")\n"
            + "end\n"
            + "x = hello()");

        // Assert
        Assert.Equal(["say: hi"], _host.Calls);
        Assert.Equal((4, 5), (error.Line, error.Column));
        Assert.Contains("hello() returns no value to store", error.Message);
    }

    [Fact]
    public async Task Function_InAnIncludedScript_CanBeCalledByTheScriptIncludingIt()
    {
        // Arrange
        var options = new ScriptRunOptions
        {
            ReadInclude = _ => "function shout(x)\n    return text.upper(x) + \"!\"\nend",
        };

        // Act
        var calls = await RunAsync("script.include(\"_Lib\")\ndialog.message(shout(\"hi\"))", options);

        // Assert
        Assert.Equal(["say: HI!"], calls);
    }

    [Fact]
    public async Task Function_InAnIncludedScript_SaysItsErrorsAtTheCall_WithItsPlaceThere()
    {
        // Arrange
        var options = new ScriptRunOptions
        {
            ReadInclude = _ => "function half(x)\n    return x / 0\nend\nfunction twice(x)\n    return half(x)\nend",
        };

        // Act
        var error = await Assert.ThrowsAsync<ScriptException>(
            () => new ScriptEngine().RunAsync("script.include(\"_Lib\")\n  x = twice(4)", _host, options));

        // Assert
        Assert.Equal((2, 7), (error.Line, error.Column));
        Assert.Equal("twice(): in _Lib, line 2, column 14: Division by zero", error.Message);
    }

    [Fact]
    public async Task Function_IncludedTwice_IsDefinedAgain_ButNotOverTheScriptsOwn()
    {
        // Arrange
        var options = new ScriptRunOptions { ReadInclude = _ => "function f()\n    return 1\nend" };

        // Act
        var calls = await RunAsync(
            "script.include(\"_Lib\")\nscript.include(\"_Lib\")\ndialog.message(text(f()))",
            options);
        var error = await Assert.ThrowsAsync<ScriptException>(
            () => new ScriptEngine().RunAsync("function f()\nend\nscript.include(\"_Lib\")", _host, options));

        // Assert
        Assert.Equal(["say: 1"], calls);
        Assert.Equal(3, error.Line);
        Assert.Contains("in _Lib, line 1, column 1: There is already a function f(), on line 1", error.Message);
    }

    [Theory]
    [InlineData("for x in \"abc\"\nend", 1, 10, "'for' goes through a list, not a text")]
    [InlineData("function dialog.message()\nend", 1, 10, "can't contain '.'")]
    [InlineData("function text(x)\nend", 1, 1, "text() is a built-in function: give yours another name")]
    [InlineData("function f()\nend\nfunction F()\nend", 3, 1, "There is already a function f(), on line 1")]
    [InlineData("function f(a)\nend\nf()", 3, 1, "f() takes 1 argument, not 0")]
    [InlineData("function f()\nend\nf(1, 2)", 3, 1, "f() takes no arguments, not 2")]
    [InlineData("function f()\nend\nx = f", 3, 5, "to call the function, write f()")]
    [InlineData("function f(n)\n    return f(n + 1)\nend\nf(1)", 2, 12, "more than 100 levels deep: does f() call")]
    [InlineData("function f()\n    return y\nend\nf()", 2, 12, "Unknown variable 'y'")]
    public async Task Errors_SayWhatAndWhere(string script, int line, int column, string message)
    {
        // Act
        var error = await RunWithErrorAsync(script);

        // Assert
        Assert.Equal((line, column), (error.Line, error.Column));
        Assert.Contains(message, error.Message);
    }

    [Fact]
    public async Task Function_LocalsDontLeak_IntoTheScript()
    {
        // Act
        var error = await RunWithErrorAsync(
            "function f()\n"
            + "    inside = 1\n"
            + "end\n"
            + "f()\n"
            + "dialog.message(text(inside))");

        // Assert
        Assert.Contains("Unknown variable 'inside'", error.Message);
    }
}
