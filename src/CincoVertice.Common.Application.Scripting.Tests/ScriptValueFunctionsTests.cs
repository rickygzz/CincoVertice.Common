using Xunit;

namespace CincoVertice.Common.Application.Scripting.Tests;

/// <summary>break and continue, maps, and the functions of text, math, list and map that work on values alone.</summary>
public class ScriptValueFunctionsTests
{
    private readonly FakeScriptHost _host = new();

    private async Task<string> ShowAsync(string expression)
    {
        await new ScriptEngine().RunAsync($"dialog.message(text({expression}))", _host);

        return Assert.Single(_host.Calls)["say: ".Length..];
    }

    private async Task<List<string>> RunAsync(string script)
    {
        await new ScriptEngine().RunAsync(script, _host);

        return _host.Calls;
    }

    private async Task<ScriptException> RunWithErrorAsync(string script) =>
        await Assert.ThrowsAsync<ScriptException>(() => new ScriptEngine().RunAsync(script, _host));

    [Fact]
    public async Task BreakAndContinue_LeaveTheLoop_OrGoOnWithTheNextItem()
    {
        // Act
        var calls = await RunAsync(
            "for n in list.range(1, 10)\n"
            + "    if n % 2 == 0\n"
            + "        continue\n"
            + "    end\n"
            + "    if n > 6\n"
            + "        break\n"
            + "    end\n"
            + "    dialog.message(text(n))\n"
            + "end\n"
            + "dialog.message(\"after \" + text(n))");

        // Assert
        Assert.Equal(["say: 1", "say: 3", "say: 5", "say: after 7"], calls);
    }

    [Fact]
    public async Task Break_InAnInnerLoop_LeavesOnlyIt_AndInAFunction_DoesntLeaveTheFunction()
    {
        // Act
        var calls = await RunAsync(
            "function firstEven(xs)\n"
            + "    found = 0\n"
            + "    for x in xs\n"
            + "        if x % 2 == 0\n"
            + "            found = x\n"
            + "            break\n"
            + "        end\n"
            + "    end\n"
            + "    return found\n"
            + "end\n"
            + "for a in [1, 2]\n"
            + "    for b in [1, 2, 3]\n"
            + "        if b == 2\n"
            + "            break\n"
            + "        end\n"
            + "        dialog.message(text(a) + text(b))\n"
            + "    end\n"
            + "end\n"
            + "dialog.message(text(firstEven([3, 8, 4])))");

        // Assert
        Assert.Equal(["say: 11", "say: 21", "say: 8"], calls);
    }

    [Theory]
    [InlineData("{\"name\": \"Ann\", \"age\": 30}[\"NAME\"]", "Ann")]
    [InlineData("{\"name\": \"Ann\", \"age\": 30}", "{name: Ann, age: 30}")]
    [InlineData("{\"a\": 1} + {\"b\": 2, \"A\": 3}", "{a: 3, b: 2}")]
    [InlineData("{\"a\": [1, {\"b\": true}]}[\"a\"][2][\"b\"]", "true")]
    [InlineData("{\"a\": 1, \"b\": 2} == {\"b\": 2, \"a\": 1}", "true")]
    [InlineData("{\"a\": 1} == {\"a\": \"1\"}", "false")]
    [InlineData("map.keys({\"a\": 1, \"b\": 2})", "[a, b]")]
    [InlineData("map.values({\"a\": 1, \"b\": 2})", "[1, 2]")]
    [InlineData("map.length({})", "0")]
    [InlineData("map.has({\"a\": 1}, \"A\")", "true")]
    [InlineData("map.get({\"a\": 1}, \"b\", 0)", "0")]
    [InlineData("map.set({\"a\": 1}, \"b\", 2)", "{a: 1, b: 2}")]
    [InlineData("map.set({\"a\": 1}, \"a\", 5)", "{a: 5}")]
    [InlineData("map.remove({\"a\": 1, \"b\": 2}, \"A\")", "{b: 2}")]
    public async Task Maps(string expression, string expected)
    {
        Assert.Equal(expected, await ShowAsync(expression));
    }

    [Theory]
    [InlineData("text.split(\"a,b,,c\", \",\")", "[a, b, , c]")]
    [InlineData("text.join([\"a\", 1, true], \", \")", "a, 1, true")]
    [InlineData("text.join([\"a\", \"b\"])", "ab")]
    [InlineData("text.substring(\"Hello\", 2, 3)", "ell")]
    [InlineData("text.substring(\"Hello\", 4)", "lo")]
    [InlineData("text.substring(\"Hello\", 9)", "")]
    [InlineData("text.indexof(\"Hello\", \"LL\")", "3")]
    [InlineData("text.indexof(\"Hello\", \"x\")", "0")]
    [InlineData("text.startswith(\"Hello\", \"he\")", "true")]
    [InlineData("text.endswith(\"Hello\", \"x\")", "false")]
    [InlineData("text.match(\"Order DEV-123 done\", \"([a-z]+)-(\\\\d+)\")", "[DEV-123, DEV, 123]")]
    [InlineData("text.match(\"none\", \"\\\\d+\")", "[]")]
    [InlineData("text.regexreplace(\"a1b22\", \"\\\\d+\", \"#\")", "a#b#")]
    [InlineData("text.regexreplace(\"John Smith\", \"(\\\\w+) (\\\\w+)\", \"$2, $1\")", "Smith, John")]
    public async Task Texts(string expression, string expected)
    {
        Assert.Equal(expected, await ShowAsync(expression));
    }

    [Fact]
    public async Task Text_SplitAtNewLines_TakesAnyLineEnding_AsAFileHasThem()
    {
        // Arrange
        _host.Files["notes.txt"] = "one\r\ntwo\nthree";

        // Act / Assert
        Assert.Equal("[one, two, three]", await ShowAsync("text.split(file.read(\"notes.txt\"), \"\\n\")"));
    }

    [Theory]
    [InlineData("math.round(2.5)", "3")]
    [InlineData("math.round(-2.5)", "-3")]
    [InlineData("math.round(3.14159, 2)", "3.14")]
    [InlineData("math.floor(-1.5)", "-2")]
    [InlineData("math.ceiling(1.2)", "2")]
    [InlineData("math.abs(-4)", "4")]
    [InlineData("math.min(3, 1, 2)", "1")]
    [InlineData("math.max([3, 10, 2])", "10")]
    [InlineData("math.random(5, 5)", "5")]
    public async Task Math(string expression, string expected)
    {
        Assert.Equal(expected, await ShowAsync(expression));
    }

    [Fact]
    public async Task Math_Random_IsAWholeNumberFromOneToTheOther()
    {
        // Act
        HashSet<string> seen = [];

        for (int i = 0; i < 200; i++)
        {
            _host.Calls.Clear();
            seen.Add(await ShowAsync("math.random(1, 3)"));
        }

        // Assert
        Assert.Equal(["1", "2", "3"], seen.Order());
    }

    [Theory]
    [InlineData("list.sort([3, 1, 2])", "[1, 2, 3]")]
    [InlineData("list.sort([\"b\", \"A\", \"a\", \"C\"])", "[A, a, b, C]")]
    [InlineData("list.reverse([1, 2, 3])", "[3, 2, 1]")]
    [InlineData("list.slice([1, 2, 3, 4], 2, 2)", "[2, 3]")]
    [InlineData("list.slice([1, 2, 3], 2)", "[2, 3]")]
    [InlineData("list.slice([1, 2], 5)", "[]")]
    [InlineData("list.indexof([\"a\", \"b\"], \"b\")", "2")]
    [InlineData("list.indexof([[1], [2]], [2])", "2")]
    [InlineData("list.indexof([1], \"1\")", "0")]
    public async Task Lists(string expression, string expected)
    {
        Assert.Equal(expected, await ShowAsync(expression));
    }

    [Theory]
    [InlineData("x = {\"a\": 1}[\"b\"]", "The map has no 'b': it has a; map.get(m, name, value) gives a value then")]
    [InlineData("x = {\"a\": 1}[1]", "A map's names are texts, not a number")]
    [InlineData("x = {1: 2}", "A map's names are texts, in quotes")]
    [InlineData("x = {a: 2}", "Unknown variable 'a'")]
    [InlineData("x = {\"a\": 1, \"A\": 2}", "The map has 'A' twice")]
    [InlineData("x = map.keys([1])", "map.keys(): argument 1 must be a map, not a list")]
    [InlineData("x = 5[1]", "Only a list or a map has items to pick with [ ], not a number")]
    [InlineData("x = text.split(\"a\", \"\")", "text.split(): the separator can't be empty")]
    [InlineData("x = text.match(\"a\", \"(\")", "text.match(): the pattern isn't valid")]
    [InlineData("x = text.substring(\"a\", 0)", "the start must be a whole number from 1")]
    [InlineData("x = math.min([])", "math.min(): the list is empty")]
    [InlineData("x = math.max(1, \"2\")", "give numbers, or a list of numbers, not a text")]
    [InlineData("x = math.random(3, 1)", "to (1) is less than from (3)")]
    [InlineData("x = math.round(1, 16)", "the digits must be a whole number from 0 to 15")]
    [InlineData("x = list.sort([1, \"a\"])", "sorts a list of numbers or a list of texts")]
    public async Task Errors_SayWhatIsWrong(string script, string message)
    {
        // Act
        var error = await RunWithErrorAsync(script);

        // Assert
        Assert.Contains(message, error.Message);
    }
}
