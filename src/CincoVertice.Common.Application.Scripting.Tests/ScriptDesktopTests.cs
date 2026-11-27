using System.Drawing;
using Xunit;

namespace CincoVertice.Common.Application.Scripting.Tests;

/// <summary>The mouse, windows' places and sizes, waiting for windows and programs, files and folders.</summary>
public class ScriptDesktopTests
{
    private readonly FakeScriptHost _host = new();

    private async Task<List<string>> RunAsync(string script)
    {
        await new ScriptEngine().RunAsync(script, _host);

        return _host.Calls;
    }

    private async Task<ScriptException> RunWithErrorAsync(string script) =>
        await Assert.ThrowsAsync<ScriptException>(() => new ScriptEngine().RunAsync(script, _host));

    [Fact]
    public async Task Mouse_MovesClicksAndScrolls()
    {
        // Act
        var calls = await RunAsync(
            "p = mouse.position()\n"
            + "mouse.move(p[1] + 5, p[2] - 30)\n"
            + "mouse.click()\n"
            + "mouse.click(\"Right\")\n"
            + "mouse.click(\"left\", 2)\n"
            + "mouse.scroll(-3)");

        // Assert
        Assert.Equal(
            ["mouse: 15, -10", "down: left", "up: left", "down: right", "up: right", "down: left", "up: left",
                "down: left", "up: left", "scroll: -3"],
            calls);
    }

    [Fact]
    public async Task Mouse_WithAWindow_IsFromItsTopLeftCorner()
    {
        // Arrange
        _host.NumberedWindows[7] = new FakeWindow("Editor", "notepad") { Bounds = new Rectangle(-1900, 50, 800, 600) };

        // Act
        var calls = await RunAsync("mouse.move(10, 20, 7)");

        // Assert
        Assert.Equal(["mouse: -1890, 70"], calls);
    }

    [Fact]
    public async Task Mouse_Drag_HoldsTheLeftButton_AndMovesInSteps()
    {
        // Arrange
        _host.MousePosition = new Point(0, 0);

        // Act
        var calls = await RunAsync("mouse.drag(100, 50)");

        // Assert
        Assert.Equal("down: left", calls[0]);
        Assert.Equal("up: left", calls[^1]);
        Assert.Equal(10, calls.Count(call => call.StartsWith("mouse: ", StringComparison.Ordinal)));
        Assert.Contains("mouse: 50, 25", calls);
        Assert.Equal("mouse: 100, 50", calls[^3]);
    }

    [Fact]
    public async Task Mouse_DownAndUp_ForADragOfYourOwn()
    {
        // Act
        var calls = await RunAsync("mouse.down(\"middle\")\nmouse.up(\"middle\")\nmouse.down()\nmouse.up()");

        // Assert
        Assert.Equal(["down: middle", "up: middle", "down: left", "up: left"], calls);
    }

    [Fact]
    public async Task Window_PositionMoveAndResize()
    {
        // Arrange
        _host.NumberedWindows[7] = new FakeWindow("Editor", "notepad") { Bounds = new Rectangle(10, 20, 300, 200) };

        // Act
        var calls = await RunAsync(
            "dialog.message(text(window.position(7)))\n"
            + "window.move(7, -1900, 0)\n"
            + "window.resize(7, 1280, 720)\n"
            + "dialog.message(text(window.position(7)))");

        // Assert
        Assert.Equal(
            ["say: [10, 20, 300, 200]", "bounds: 7 -1900, 0, 300, 200", "bounds: 7 -1900, 0, 1280, 720",
                "say: [-1900, 0, 1280, 720]"],
            calls);
    }

    [Fact]
    public async Task Window_ListAndProcess_GoThroughEveryWindow()
    {
        // Arrange
        _host.NumberedWindows[3] = new FakeWindow("Inbox - Outlook", "outlook");
        _host.NumberedWindows[4] = new FakeWindow("Notes", "notepad");

        // Act
        var calls = await RunAsync(
            "for w in window.list()\n"
            + "    dialog.message(window.process(w) + \": \" + window.title(w))\n"
            + "end");

        // Assert
        Assert.Equal(["say: outlook: Inbox - Outlook", "say: notepad: Notes"], calls);
    }

    [Fact]
    public async Task Window_Wait_GivesTheWindowOnceItShows()
    {
        // Arrange: it opens after the third look
        int looks = 0;
        _host.OnWait = () =>
        {
            if (++looks == 3)
            {
                _host.NumberedWindows[9] = new FakeWindow("Untitled - Notepad", "notepad");
            }
        };

        // Act
        var calls = await RunAsync("dialog.message(text(window.wait(\"notepad\", 5)))");

        // Assert
        Assert.Equal(["wait: 100", "wait: 100", "wait: 100", "say: 9"], calls);
    }

    [Fact]
    public async Task Window_Wait_GivesZero_WhenTheSecondsRunOut()
    {
        // Act
        var calls = await RunAsync("dialog.message(text(window.wait(\"notepad\", 1)))");

        // Assert: 10 looks of 100 milliseconds
        Assert.Equal(10, calls.Count(call => call == "wait: 100"));
        Assert.Equal("say: 0", calls[^1]);
    }

    [Fact]
    public async Task Window_WaitClose_AndProcess_WaitCloseAndEnd()
    {
        // Arrange
        _host.NumberedWindows[3] = new FakeWindow("Report", "winword");
        _host.NumberedWindows[4] = new FakeWindow("Calc", "calc");
        _host.OnWait = () => _host.NumberedWindows.Remove(3);

        // Act
        var calls = await RunAsync(
            "dialog.message(text(window.waitclose(3, 2)))\n"
            + "dialog.message(text(process.waitclose(\"calc\", 0)))\n"
            + "dialog.message(text(process.end(\"calc.exe\")))\n"
            + "dialog.message(text(process.waitclose(\"calc\", 0)))");

        // Assert
        Assert.Equal(["wait: 100", "say: true", "say: false", "end: calc", "say: 1", "say: true"], calls);
    }

    [Fact]
    public async Task Shell_RunWait_GivesTheExitCode()
    {
        // Arrange
        _host.ExitCode = 3;

        // Act
        var calls = await RunAsync("dialog.message(text(shell.runwait(\"robocopy.exe\", \"a b\")))");

        // Assert
        Assert.Equal(["runwait: robocopy.exe [a b] 600000", "say: 3"], calls);
    }

    [Fact]
    public async Task Files_CopyMoveDelete_AndFolders()
    {
        // Arrange
        _host.Files["C:\\in\\a.txt"] = "a";
        _host.Files["C:\\in\\b.txt"] = "b";
        _host.Folders.Add("C:\\in\\old");

        // Act
        var calls = await RunAsync(
            "file.copy(\"C:\\\\in\\\\a.txt\", \"C:\\\\in\\\\c.txt\")\n"
            + "file.move(\"C:\\\\in\\\\b.txt\", \"C:\\\\in\\\\a.txt\", true)\n"
            + "file.delete(\"C:\\\\in\\\\c.txt\")\n"
            + "if not folder.exists(\"C:\\\\out\")\n"
            + "    folder.create(\"C:\\\\out\")\n"
            + "end\n"
            + "dialog.message(text(folder.files(\"C:\\\\in\", \"*.txt\")) + text(folder.folders(\"C:\\\\in\")))");

        // Assert
        Assert.Equal(
            ["copy: C:\\in\\a.txt -> C:\\in\\c.txt", "move: C:\\in\\b.txt -> C:\\in\\a.txt", "delete: C:\\in\\c.txt",
                "create: C:\\out", "files: C:\\in [*.txt]", "say: [C:\\in\\a.txt][C:\\in\\old]"],
            calls);
    }

    [Theory]
    [InlineData("C:\\\\in\\\\report.pdf", "report.pdf")]
    [InlineData("C:\\\\in\\\\old\\\\", "old")]
    [InlineData("notes.txt", "notes.txt")]
    public async Task File_Name_IsThePathsLastPart(string path, string name)
    {
        // Act
        var calls = await RunAsync($"dialog.message(file.name(\"{path}\"))");

        // Assert
        Assert.Equal([$"say: {name}"], calls);
    }

    [Fact]
    public async Task Dialogs_GiveThePath_AndCancelStops()
    {
        // Arrange
        _host.Paths.Enqueue("C:\\in\\a.txt");
        _host.Paths.Enqueue("C:\\out");
        _host.Paths.Enqueue(null);

        // Act
        var calls = await RunAsync(
            "dialog.message(dialog.openfile(\"Pick\", \"*.txt\"))\n"
            + "dialog.message(dialog.folder(\"Where?\"))\n"
            + "x = dialog.savefile(\"Save as\", \"notes.txt\")\n"
            + "dialog.message(\"never\")");

        // Assert
        Assert.Equal(
            ["OpenFile: Pick [*.txt]", "say: C:\\in\\a.txt", "Folder: Where? []", "say: C:\\out",
                "SaveFile: Save as [notes.txt]"],
            calls);
    }

    [Theory]
    [InlineData("mouse.click(\"back\")", "the button must be \"left\", \"right\" or \"middle\", not \"back\"")]
    [InlineData("mouse.click(\"left\", 11)", "the times must be a whole number from 1 to 10, not 11")]
    [InlineData("mouse.move(1.5, 2)", "argument 1 must be a whole number")]
    [InlineData("mouse.scroll(101)", "the steps must be a whole number from -100 to 100")]
    [InlineData("mouse.move(1, 2, 0)", "the window is 0, which is none")]
    [InlineData("x = window.position(5)", "window.position(): the window is closed.")]
    [InlineData("window.resize(5, 0, 10)", "window.resize(): the window is closed.")]
    [InlineData("x = window.wait(\"a\", 601)", "the seconds must be from 0 to 600")]
    [InlineData("x = window.wait(\"\", 1)", "the title is empty")]
    [InlineData("file.copy(\"a.txt\", \"b.txt\", \"yes\")", "argument 3 must be true or false")]
    [InlineData("file.delete(\"gone.txt\")", "file.delete(): Could not find file 'gone.txt'.")]
    [InlineData("x = folder.files(\" \")", "the folder name is empty")]
    public async Task Errors_SayWhatIsWrong(string script, string message)
    {
        // Act
        var error = await RunWithErrorAsync(script);

        // Assert
        Assert.Contains(message, error.Message);
    }

    [Fact]
    public async Task Errors_ResizeToZero_OnAWindowThatIsOpen_SaysTheSize()
    {
        // Arrange
        _host.NumberedWindows[5] = new FakeWindow("Editor", "notepad");

        // Act
        var error = await RunWithErrorAsync("window.resize(5, 0, 10)");

        // Assert
        Assert.Contains("the width must be a whole number from 1 to 100000, not 0", error.Message);
    }

    [Fact]
    public async Task Errors_RunWait_TooLong_SaysItsLeftRunning()
    {
        // Arrange
        _host.ExitCode = null;

        // Act
        var error = await RunWithErrorAsync("x = shell.runwait(\"setup.exe\")");

        // Assert
        Assert.Equal("shell.runwait(): setup.exe still runs after 10 minutes; it's left running", error.Message);
    }
}
