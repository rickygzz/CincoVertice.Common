using System.Drawing;
using System.Globalization;
using CincoVertice.Common.Application.Scripting.Interfaces;
using CincoVertice.Common.Application.Scripting.Models;

namespace CincoVertice.Common.Application.Scripting.Functions;

/// <summary>
///     The functions available in scripts, grouped in modules (module.function); only the conversions number() and
///     text() are global, since they take any value. Names are case-insensitive.
/// </summary>
public static class BuiltInFunctions
{
    // A longer wait is more likely a mistake (seconds instead of milliseconds) than intended
    private const int MaxWaitMilliseconds = 10 * 60 * 1000;

    // More key presses than this is more likely a mistake than intended
    private const int MaxPressTimes = 100;

    // Enough for any loop a script runs, small enough to be a mistake past it
    private const int MaxRangeLength = 100_000;

    // Beyond any screen's pixels; a click repeated more is a mistake; a wheel turned further, too
    private const int MaxPixel = 100_000;
    private const int MaxClickTimes = 10;
    private const int MaxScrollNotches = 100;

    // A drag: the steps the pointer moves in, and the time between them
    private const int DragSteps = 10;
    private const int DragStepMilliseconds = 10;

    // How often window.wait and the like look again
    private const int PollMilliseconds = 100;

    // system.waitidle measures the load over this long at a time, so a short peak doesn't count as busy
    public const int LoadSampleMilliseconds = 5000;

    /// <summary>The highest zone number window.tozone takes.</summary>
    public const int MaxZone = 99;

    private const int MaxQuietSeconds = 60 * 60;
    private const int MaxIdleWaitMinutes = 120;

    /// <summary>How date.now() writes the date and time: sortable, and read back by date.format.</summary>
    public const string DateFormat = "yyyy-MM-dd HH:mm:ss";

    /// <summary>How long window.activateoropen waits for the window of the program it started.</summary>
    public const int OpenWaitMilliseconds = 10_000;

    private const int OpenCheckMilliseconds = 250;

    /// <param name="host">What scripts do on the desktop.</param>
    /// <param name="globals">The global variables.</param>
    /// <param name="argument">What script.argument() returns; empty for none.</param>
    /// <param name="includeAsync">Runs the script with the given name with the caller's variables.</param>
    public static IReadOnlyDictionary<string, ScriptFunction> Create(
        IScriptHost host,
        IScriptVariableStore globals,
        string argument,
        Func<string, Task> includeAsync)
    {
        return new ScriptFunction[]
        {
            // dialog: ask the user, wait for the answer
            new("dialog.ask", 1, 2, async a => await host.AskAsync(a.Text(0), a.Text(1, string.Empty))
                ?? throw new ScriptStopException()),
            // form(title, prompts, defaults): one dialog with a box per prompt; returns the answers as a list
            new("dialog.form", 2, 3, a => FormAsync(host, a)),
            new("dialog.message", 1, 1, async a => { await host.SayAsync(a.Text(0)); return ScriptValue.Nothing; }),
            new("dialog.confirm", 1, 1, async a => await host.ConfirmAsync(a.Text(0))),

            new("clipboard.gettext", 0, 0, _ => Task.FromResult<object>(host.GetClipboard())),
            new("clipboard.settext", 1, 1, a => Done(() => host.SetClipboard(a.Text(0)))),
            new("clipboard.clear", 0, 0, _ => Done(() => host.SetClipboard(string.Empty))),
            new("clipboard.pasteastext", 0, 0, _ => PasteAsync(host, host.GetClipboard())),
            // paste(text): faster than keyboard.type for long texts, and editors don't auto-indent it
            new("clipboard.paste", 1, 1, a => PasteAsync(host, a.Text(0))),

            new("keyboard.type", 1, 1, async a => { await host.TypeAsync(a.Text(0)); return ScriptValue.Nothing; }),
            // press("Ctrl+V"), press("Tab", 3): keys as in hotkeys.cfg
            new("keyboard.press", 1, 2, async a =>
            {
                await host.PressAsync(a.Text(0), ToTimes(a));

                return ScriptValue.Nothing;
            }),

            // title() of the active window, title(w) of a window process.window() or window.find() gave
            new("window.title", 0, 1, a => Value(a.Count == 0
                ? host.GetActiveWindowTitle()
                : host.GetWindowTitle(WindowOf(a, 0)))),
            new("window.tozone", 1, 1, a =>
                Done(() => host.MoveActiveWindowToZone((int)Whole(a, 0, "the zone", 1, MaxZone)))),
            new("window.tomouse", 0, 0, _ => Done(host.MoveActiveWindowToPointer)),
            // activate("Notepad") by a part of its title, or activate(w) a window's number
            new("window.activate", 1, 1, a => Value(a.Value(0) is decimal
                ? host.ActivateWindow(WindowOf(a, 0))
                : host.ActivateWindow(TitlePart(a)))),
            new("window.activateoropen", 2, 3, a => ActivateOrOpenAsync(host, a)),
            new("window.ontop", 0, 2, a => Value(OnTop(host, a))),

            // A window is a number, its handle: kept in a variable, or with global.set between runs
            new("window.find", 1, 1, a => Value(host.FindWindow(TitlePart(a)))),
            new("window.active", 0, 0, _ => Value(host.GetActiveWindow())),
            new("window.state", 1, 1, a =>
                Value(host.GetWindowState(WindowOf(a, 0)).ToString().ToLowerInvariant())),
            new("window.hide", 1, 1, a => Change(host, a, ScriptWindowChange.Hide)),
            new("window.show", 1, 1, a => Change(host, a, ScriptWindowChange.Show)),
            new("window.minimize", 1, 1, a => Change(host, a, ScriptWindowChange.Minimize)),
            new("window.maximize", 1, 1, a => Change(host, a, ScriptWindowChange.Maximize)),
            new("window.restore", 1, 1, a => Change(host, a, ScriptWindowChange.Restore)),
            new("window.close", 1, 1, a => Change(host, a, ScriptWindowChange.Close)),
            // position(w): [x, y, width, height] as the user sees it, in screen pixels
            new("window.position", 1, 1, a => Value(Numbers(BoundsOf(host, a)))),
            new("window.move", 3, 3, a => Done(() =>
                host.SetWindowBounds(WindowOf(a, 0), BoundsOf(host, a) with { X = Pixel(a, 1), Y = Pixel(a, 2) }))),
            new("window.resize", 3, 3, a => Done(() => host.SetWindowBounds(
                WindowOf(a, 0),
                BoundsOf(host, a) with { Width = Size(a, 1, "the width"), Height = Size(a, 2, "the height") }))),
            new("window.list", 0, 0, _ => Value(Numbers(host.GetWindows()))),
            new("window.process", 1, 1, a => Value(host.GetWindowProcess(WindowOf(a, 0)))),
            // wait(title, seconds): the window once one with the title shows, or 0 when the seconds run out
            new("window.wait", 2, 2, a => WaitForWindowAsync(host, a)),
            new("window.waitclose", 2, 2, a => WaitUntilAsync(
                host,
                Seconds(a, 1),
                () => host.GetWindowState(WindowOf(a, 0)) == ScriptWindowState.Closed)),

            // mouse: in screen pixels; or, with a window's number after them, from its top left corner
            new("mouse.position", 0, 0, _ => Value(Numbers(host.GetMousePosition()))),
            new("mouse.move", 2, 3, a => Done(() => host.MoveMouse(PointOf(host, a, 0)))),
            new("mouse.click", 0, 2, a => Done(() => Click(host, a))),
            new("mouse.down", 0, 1, a => Done(() => host.PressMouseButton(ButtonOf(a, 0), true))),
            new("mouse.up", 0, 1, a => Done(() => host.PressMouseButton(ButtonOf(a, 0), false))),
            // drag(x, y): the left button held from where the pointer is to there
            new("mouse.drag", 2, 3, a => DragAsync(host, a)),
            // scroll(3) up, scroll(-3) down, in the wheel's steps
            new("mouse.scroll", 1, 1, a => Done(() =>
                host.ScrollMouse((int)Whole(a, 0, "the steps", -MaxScrollNotches, MaxScrollNotches)))),

            // process: programs running, by the name of their exe
            new("process.isrunning", 1, 1, a => Value(host.IsProcessRunning(ProcessName(a)))),
            new("process.window", 1, 1, a =>
                Value(host.GetProcessWindows(ProcessName(a)).FirstOrDefault())),
            new("process.windows", 1, 1, a => Value(host.GetProcessWindows(ProcessName(a))
                .Select(window => (object)(decimal)window).ToList().AsReadOnly())),
            // end(name): every program running with the name, at once; how many
            new("process.end", 1, 1, a => Value(host.EndProcesses(ProcessName(a)))),
            new("process.waitclose", 2, 2, a =>
            {
                string name = ProcessName(a);

                return WaitUntilAsync(host, Seconds(a, 1), () => !host.IsProcessRunning(name));
            }),

            new("shell.open", 1, 1, a => Done(() => host.Open(a.Text(0)))),
            new("shell.run", 1, 2, a => Done(() => host.Run(a.Text(0), a.Text(1, string.Empty)))),
            // runwait(program, arguments): its exit code, once it ends
            new("shell.runwait", 1, 2, a => RunAndWaitAsync(host, a)),

            new("tray.notify", 1, 1, a => Done(() => host.Notify(a.Text(0)))),

            // file: text files, in the scripts folder unless the path is full
            new("file.read", 1, 1, a => Value(host.ReadFile(FilePath(a)))),
            new("file.write", 2, 2, a => Done(() => host.WriteFile(FilePath(a), a.Text(1)))),
            new("file.append", 2, 2, a => Done(() => host.AppendFile(FilePath(a), a.Text(1)))),
            new("file.exists", 1, 1, a => Value(host.FileExists(FilePath(a)))),
            // copy(from, to), copy(from, to, true) to replace a file that's there; move the same
            new("file.copy", 2, 3, a => Done(() => host.CopyFile(FilePath(a), PathAt(a, 1), ReplacesExisting(a)))),
            new("file.move", 2, 3, a => Done(() => host.MoveFile(FilePath(a), PathAt(a, 1), ReplacesExisting(a)))),
            // delete(path): to the Recycle Bin
            new("file.delete", 1, 1, a => Done(() => host.DeleteFile(FilePath(a)))),
            // name("C:\\in\\a.txt") is "a.txt": a path's last part, or a folder's name
            new("file.name", 1, 1, a => Value(Path.GetFileName(FilePath(a).TrimEnd('\\', '/')))),

            new("folder.exists", 1, 1, a => Value(host.FolderExists(FolderPath(a)))),
            new("folder.create", 1, 1, a => Done(() => host.CreateFolder(FolderPath(a)))),
            // files(path), files(path, "*.txt"): full paths, in name order
            new("folder.files", 1, 2, a => Value(Texts(host.GetFiles(FolderPath(a), a.Text(1, "*"))))),
            new("folder.folders", 1, 1, a => Value(Texts(host.GetFolders(FolderPath(a))))),

            // openfile(title, "*.txt"), savefile(title, name), folder(title): the full path; Cancel stops the script
            new("dialog.openfile", 1, 2, a => ChoosePathAsync(host, a, ScriptPathDialog.OpenFile, "*.*")),
            new("dialog.savefile", 1, 2, a => ChoosePathAsync(host, a, ScriptPathDialog.SaveFile, string.Empty)),
            new("dialog.folder", 1, 1, a => ChoosePathAsync(host, a, ScriptPathDialog.Folder, string.Empty)),

            // date: now, as text, and any date written as you like
            new("date.now", 0, 0, _ => Value(host.Now.ToString(DateFormat, CultureInfo.InvariantCulture))),
            new("date.format", 1, 2, a => Value(FormatDate(host, a))),

            // waitidle(cpu, disk, seconds, minutes): true once both stay at or under their percent for the seconds;
            // false when the minutes run out first
            new("system.waitidle", 4, 4, a => WaitIdleAsync(host, a)),

            new("script.wait", 1, 1, async a =>
            {
                await host.WaitAsync(ToMilliseconds(a));

                return ScriptValue.Nothing;
            }),
            new("script.stop", 0, 0, _ => throw new ScriptStopException()),
            // argument(): the value after the shortcut in hotkeys.cfg; argument(default) when there is none
            new("script.argument", 0, 1, a => Value(argument.Length > 0 ? argument : a.Text(0, string.Empty))),
            new("script.include", 1, 1, a => IncludeAsync(includeAsync, a)),

            // global: values kept between runs and shared by all scripts
            new("global.set", 2, 2, a => Done(() => globals.Set(GlobalName(a), a.Value(1)))),
            new("global.get", 1, 2, a => Value(GetGlobal(globals, a))),
            new("global.has", 1, 1, a => Value(globals.TryGet(GlobalName(a), out _))),
            new("global.remove", 1, 1, a => Done(() => globals.Remove(GlobalName(a)))),
            new("global.names", 0, 0, _ => Value(globals.GetNames().Cast<object>().ToList().AsReadOnly())),

            new("text.length", 1, 1, a => Value(NotList(a, "list.length").Length)),
            new("text.upper", 1, 1, a => Value(a.Text(0).ToUpperInvariant())),
            new("text.lower", 1, 1, a => Value(a.Text(0).ToLowerInvariant())),
            new("text.trim", 1, 1, a => Value(a.Text(0).Trim())),
            new("text.replace", 3, 3, a => Value(Replace(a))),
            // Ignores case: text.contains("Hello", "hello") is true
            new("text.contains", 2, 2, a => Value(
                NotList(a, "list.contains").Contains(a.Text(1), StringComparison.OrdinalIgnoreCase))),
            // For web addresses: text.urlencode("a b&c") is "a%20b%26c"
            new("text.urlencode", 1, 1, a => Value(Uri.EscapeDataString(a.Text(0)))),

            new("list.length", 1, 1, a => Value(a.List(0).Count)),
            // An item equal to the value (== rules)
            new("list.contains", 2, 2, a => Value(a.List(0).Any(item => ScriptValue.AreEqual(item, a.Value(1))))),
            // The whole numbers from one to the other, for a for that runs a number of times
            new("list.range", 2, 2, a => Value(Range(a))),

            // Global conversions
            new("text", 1, 1, a => Value(a.Text(0))),
            new("number", 1, 1, a => Value(ToNumber(a))),
        }
        .Concat(ValueFunctions.Create())
        .ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);
    }

    private static Task<object> Value(object value) => Task.FromResult(value);

    private static Task<object> Value(int value) => Task.FromResult<object>((decimal)value);

    private static Task<object> Value(long value) => Task.FromResult<object>((decimal)value);

    private static Task<object> Done(Action action)
    {
        action();

        return Task.FromResult(ScriptValue.Nothing);
    }

    /// <summary>
    ///     Pastes the text as plain text; the clipboard keeps what it had. Nothing happens for an empty text, e.g.
    ///     pasteastext() when the clipboard has no text.
    /// </summary>
    private static async Task<object> PasteAsync(IScriptHost host, string text)
    {
        if (text.Length > 0)
        {
            await host.PasteTextAsync(text);
        }

        return ScriptValue.Nothing;
    }

    /// <summary>
    ///     form(title, prompts, defaults): a default that is a list makes its box a fixed list of those items, the
    ///     first selected; [[items], selected] selects another. Any other default is the starting text of a text box.
    ///     Prompts without a default start empty.
    /// </summary>
    private static async Task<object> FormAsync(IScriptHost host, ScriptArguments a)
    {
        List<string> prompts = [.. a.List(1).Select(ScriptValue.ToText)];
        IReadOnlyList<object> defaults = a.Count > 2 ? a.List(2) : [];

        if (prompts.Count == 0)
        {
            throw a.Error("the list of prompts is empty");
        }

        if (defaults.Count > prompts.Count)
        {
            throw a.Error($"there are {defaults.Count} defaults for {prompts.Count} prompts");
        }

        List<FormFieldModel> fields = [];

        for (int i = 0; i < prompts.Count; i++)
        {
            object value = i < defaults.Count ? defaults[i] : string.Empty;

            if (value is not IReadOnlyList<object> choices)
            {
                fields.Add(new FormFieldModel(prompts[i], ScriptValue.ToText(value)));

                continue;
            }

            string selected = string.Empty;

            // [[items], selected]: the items, and the one to select
            if (choices.Count > 0 && choices[0] is IReadOnlyList<object> items)
            {
                if (choices.Count != 2 || choices[1] is IReadOnlyList<object>)
                {
                    throw a.Error($"the choices for '{prompts[i]}' must be [items] or [[items], selected item]");
                }

                selected = ScriptValue.ToText(choices[1]);
                choices = items;
            }

            if (choices.Count == 0)
            {
                throw a.Error($"the list of choices for '{prompts[i]}' is empty");
            }

            fields.Add(new FormFieldModel(prompts[i], selected, [.. choices.Select(ScriptValue.ToText)]));
        }

        var answers = await host.FormAsync(a.Text(0), fields) ?? throw new ScriptStopException();

        return answers.Cast<object>().ToList().AsReadOnly();
    }

    /// <summary>
    ///     Argument 1 as text, but not a list, which would otherwise be measured or searched as "[a, b]".
    /// </summary>
    private static string NotList(ScriptArguments a, string listFunction)
    {
        if (a.Value(0) is IReadOnlyList<object>)
        {
            throw a.Error($"argument 1 is a list: use {listFunction}()");
        }

        return a.Text(0);
    }

    private static string Replace(ScriptArguments a)
    {
        if (a.Text(1).Length == 0)
        {
            throw a.Error("the text to replace can't be empty");
        }

        return a.Text(0).Replace(a.Text(1), a.Text(2), StringComparison.Ordinal);
    }

    private static int ToMilliseconds(ScriptArguments a)
    {
        decimal milliseconds = a.Number(0);

        if (milliseconds < 0 || milliseconds > MaxWaitMilliseconds)
        {
            throw a.Error($"the time must be from 0 to {MaxWaitMilliseconds} milliseconds");
        }

        return (int)milliseconds;
    }

    /// <summary>
    ///     Measures the load in steps of <see cref="LoadSampleMilliseconds"/> until the CPU and the disks have been at
    ///     or under their limits for the quiet seconds in a row (true), or the minutes are over (false). A busy step
    ///     starts the quiet time again.
    /// </summary>
    private static async Task<object> WaitIdleAsync(IScriptHost host, ScriptArguments a)
    {
        decimal cpu = Whole(a, 0, "the CPU percent", 1, 100);
        decimal disk = Whole(a, 1, "the disk percent", 1, 100);
        decimal quietSeconds = Whole(a, 2, "the quiet seconds", 1, MaxQuietSeconds);
        decimal maxMinutes = Whole(a, 3, "the minutes", 1, MaxIdleWaitMinutes);

        if (quietSeconds > maxMinutes * 60)
        {
            throw a.Error($"the quiet seconds ({quietSeconds}) are longer than the minutes ({maxMinutes}) to wait");
        }

        int stepsNeeded = (int)Math.Ceiling(quietSeconds * 1000 / LoadSampleMilliseconds);
        int maxSteps = (int)(maxMinutes * 60 * 1000 / LoadSampleMilliseconds);
        int quietSteps = 0;

        for (int step = 0; step < maxSteps; step++)
        {
            SystemLoadModel load = await host.MeasureLoadAsync(LoadSampleMilliseconds);

            quietSteps = load.CpuPercent <= cpu && load.DiskPercent <= disk ? quietSteps + 1 : 0;

            if (quietSteps >= stepsNeeded)
            {
                return true;
            }
        }

        return false;
    }

    // What window.activate looks for: an empty text would match any window
    private static string TitlePart(ScriptArguments a)
    {
        string title = a.Text(0);

        return title.Trim().Length > 0 ? title : throw a.Error("the title is empty; give a part of the window's title");
    }

    private static bool OnOff(ScriptArguments a, int index) =>
        a.Value(index) is bool isOn ? isOn : throw a.Error("give true or false, or nothing to switch it");

    /// <summary>
    ///     ontop() and ontop(true) change the active window; ontop(w) and ontop(w, true) the window with that number.
    /// </summary>
    private static bool OnTop(IScriptHost host, ScriptArguments a)
    {
        if (a.Count == 0 || a.Value(0) is bool)
        {
            return host.SetActiveWindowOnTop(a.Count == 0 ? null : OnOff(a, 0));
        }

        if (a.Value(0) is not decimal)
        {
            throw a.Error(
                "give true or false, or nothing to switch it; first a window's number, as process.window() gives, "
                + "to change that window");
        }

        return host.SetWindowOnTop(WindowOf(a, 0), a.Count == 1 ? null : OnOff(a, 1));
    }

    /// <summary>
    ///     A window's number, as process.window(), window.find() and window.active() give. 0 is none, which they give
    ///     when they find nothing, so it's refused: a script that goes on with it has a mistake to show.
    /// </summary>
    private static long WindowOf(ScriptArguments a, int index)
    {
        if (a.Value(index) is not decimal number)
        {
            throw a.Error(
                $"argument {index + 1} must be a window's number, as process.window() or window.find() gives, "
                + $"not {ScriptValue.Describe(a.Value(index))}");
        }

        if (number == 0)
        {
            throw a.Error("the window is 0, which is none: process.window() and window.find() give 0 when they "
                + "find nothing, so check for it first");
        }

        if (number < 0 || number > long.MaxValue || number != decimal.Truncate(number))
        {
            throw a.Error($"{number} is not a window's number");
        }

        return (long)number;
    }

    private static async Task<object> Change(IScriptHost host, ScriptArguments a, ScriptWindowChange change) =>
        await host.ChangeWindowAsync(WindowOf(a, 0), change);

    // A program's name, as Task Manager's Details tab shows it, with or without .exe
    private static string ProcessName(ScriptArguments a)
    {
        string name = a.Text(0).Trim();

        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        return name.Length > 0 ? name : throw a.Error("the program's name is empty, e.g. \"notepad\"");
    }

    private static string FilePath(ScriptArguments a) => PathAt(a, 0);

    private static string PathAt(ScriptArguments a, int index)
    {
        string path = a.Text(index).Trim();

        return path.Length > 0 ? path : throw a.Error("the file name is empty");
    }

    private static string FolderPath(ScriptArguments a)
    {
        string path = a.Text(0).Trim();

        return path.Length > 0 ? path : throw a.Error("the folder name is empty");
    }

    private static bool ReplacesExisting(ScriptArguments a) =>
        a.Count < 3 || (a.Value(2) is bool replace ? replace : throw a.Error("argument 3 must be true or false"));

    private static IReadOnlyList<object> Texts(IEnumerable<string> texts) =>
        texts.Select(text => (object)text).ToList().AsReadOnly();

    private static IReadOnlyList<object> Numbers(IEnumerable<long> numbers) =>
        numbers.Select(number => (object)(decimal)number).ToList().AsReadOnly();

    private static IReadOnlyList<object> Numbers(Point point) => [(decimal)point.X, (decimal)point.Y];

    private static IReadOnlyList<object> Numbers(Rectangle bounds) =>
        [(decimal)bounds.X, (decimal)bounds.Y, (decimal)bounds.Width, (decimal)bounds.Height];

    /// <summary>Where the window of the first argument is, and how large; a closed one is an error.</summary>
    private static Rectangle BoundsOf(IScriptHost host, ScriptArguments a) =>
        host.GetWindowBounds(WindowOf(a, 0)) ?? throw a.Error("the window is closed.");

    // A place on the screen: a whole number, which may be negative, left of or above the main monitor
    private static int Pixel(ScriptArguments a, int index) =>
        (int)Whole(a, index, $"argument {index + 1}", -MaxPixel, MaxPixel);

    private static int Size(ScriptArguments a, int index, string what) => (int)Whole(a, index, what, 1, MaxPixel);

    /// <summary>The point of arguments index and index + 1; from the top left of the window after them, if any.</summary>
    private static Point PointOf(IScriptHost host, ScriptArguments a, int index)
    {
        var point = new Point(Pixel(a, index), Pixel(a, index + 1));

        if (a.Count <= index + 2)
        {
            return point;
        }

        Rectangle window = host.GetWindowBounds(WindowOf(a, index + 2)) ?? throw a.Error("the window is closed.");

        return new Point(window.X + point.X, window.Y + point.Y);
    }

    private static ScriptMouseButton ButtonOf(ScriptArguments a, int index)
    {
        if (a.Count <= index)
        {
            return ScriptMouseButton.Left;
        }

        return a.Text(index).Trim().ToLowerInvariant() switch
        {
            "left" => ScriptMouseButton.Left,
            "right" => ScriptMouseButton.Right,
            "middle" => ScriptMouseButton.Middle,
            _ => throw a.Error($"the button must be \"left\", \"right\" or \"middle\", not \"{a.Text(index)}\""),
        };
    }

    /// <summary>click(), click("right"), click("left", 2) for a double click: each a press and a release.</summary>
    private static void Click(IScriptHost host, ScriptArguments a)
    {
        ScriptMouseButton button = ButtonOf(a, 0);
        int times = a.Count > 1 ? (int)Whole(a, 1, "the times", 1, MaxClickTimes) : 1;

        for (int i = 0; i < times; i++)
        {
            host.PressMouseButton(button, true);
            host.PressMouseButton(button, false);
        }
    }

    /// <summary>
    ///     The left button pressed where the pointer is, moved there in steps, as a hand moves it: programs that follow
    ///     the drag see it go, not jump. Let go even when a step fails, so the button isn't left held.
    /// </summary>
    private static async Task<object> DragAsync(IScriptHost host, ScriptArguments a)
    {
        Point to = PointOf(host, a, 0);
        Point from = host.GetMousePosition();

        host.PressMouseButton(ScriptMouseButton.Left, true);

        try
        {
            for (int step = 1; step <= DragSteps; step++)
            {
                host.MoveMouse(new Point(
                    from.X + (to.X - from.X) * step / DragSteps,
                    from.Y + (to.Y - from.Y) * step / DragSteps));
                await host.WaitAsync(DragStepMilliseconds);
            }
        }
        finally
        {
            host.PressMouseButton(ScriptMouseButton.Left, false);
        }

        return ScriptValue.Nothing;
    }

    // Seconds to wait, from 0 to the longest wait, as milliseconds
    private static int Seconds(ScriptArguments a, int index)
    {
        decimal seconds = a.Number(index);

        if (seconds < 0 || seconds * 1000 > MaxWaitMilliseconds)
        {
            throw a.Error($"the seconds must be from 0 to {MaxWaitMilliseconds / 1000}");
        }

        return (int)(seconds * 1000);
    }

    /// <summary>Looks every <see cref="PollMilliseconds"/> until it's true (true), or the time runs out (false).</summary>
    private static async Task<object> WaitUntilAsync(IScriptHost host, int milliseconds, Func<bool> isDone)
    {
        for (int waited = 0; !isDone(); waited += PollMilliseconds)
        {
            if (waited >= milliseconds)
            {
                return false;
            }

            await host.WaitAsync(PollMilliseconds);
        }

        return true;
    }

    private static async Task<object> WaitForWindowAsync(IScriptHost host, ScriptArguments a)
    {
        string title = TitlePart(a);
        long window = 0;

        await WaitUntilAsync(host, Seconds(a, 1), () => (window = host.FindWindow(title)) != 0);

        return (decimal)window;
    }

    private static async Task<object> RunAndWaitAsync(IScriptHost host, ScriptArguments a)
    {
        try
        {
            return (decimal)await host.RunAndWaitAsync(a.Text(0), a.Text(1, string.Empty), MaxWaitMilliseconds);
        }
        catch (TimeoutException)
        {
            throw a.Error($"{a.Text(0)} still runs after {MaxWaitMilliseconds / 60000} minutes; it's left running");
        }
    }

    private static async Task<object> ChoosePathAsync(
        IScriptHost host,
        ScriptArguments a,
        ScriptPathDialog dialog,
        string defaultValue) =>
        await host.ChoosePathAsync(dialog, a.Text(0), a.Text(1, defaultValue)) ?? throw new ScriptStopException();

    /// <summary>
    ///     Brings the window to the front, or starts the program and waits for its window, up to
    ///     <see cref="OpenWaitMilliseconds"/>, to bring that to the front.
    /// </summary>
    /// <returns>Whether a window with the title is in front: false when the program showed none in time.</returns>
    private static async Task<object> ActivateOrOpenAsync(IScriptHost host, ScriptArguments a)
    {
        string title = TitlePart(a);

        if (host.ActivateWindow(title))
        {
            return true;
        }

        host.Run(a.Text(1), a.Text(2, string.Empty));

        for (int waited = 0; waited < OpenWaitMilliseconds; waited += OpenCheckMilliseconds)
        {
            await host.WaitAsync(OpenCheckMilliseconds);

            if (host.ActivateWindow(title))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     date.format(format) writes now; date.format(date, format) a date such as date.now() gives. The format is
    ///     .NET's (yyyy, MM, dd, HH, mm, ss, dddd...), with the names of months and days in the user's language.
    /// </summary>
    private static string FormatDate(IScriptHost host, ScriptArguments a)
    {
        DateTime date = host.Now;
        string format = a.Text(0);

        if (a.Count == 2)
        {
            string text = a.Text(0).Trim();
            format = a.Text(1);

            if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out date)
                && !DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces, out date))
            {
                throw a.Error($"'{text}' is not a date; write it as date.now() does, e.g. 2026-11-15 14:30");
            }
        }

        if (format.Length == 0)
        {
            throw a.Error("the format is empty, e.g. \"yyyy-MM-dd\"");
        }

        try
        {
            return date.ToString(format, CultureInfo.CurrentCulture);
        }
        catch (FormatException)
        {
            throw a.Error($"'{format}' is not a date format, e.g. \"yyyy-MM-dd HH:mm\"");
        }
    }

    private static decimal Whole(ScriptArguments a, int index, string what, int min, int max)
    {
        decimal value = a.Number(index);

        if (value < min || value > max || value != decimal.Truncate(value))
        {
            throw a.Error($"{what} must be a whole number from {min} to {max}, not {value}");
        }

        return value;
    }

    /// <summary>
    ///     list.range(from, to): from, from + 1, ... to; empty when to is less than from. At most
    ///     <see cref="MaxRangeLength"/> numbers, so a mistyped end can't fill the memory.
    /// </summary>
    private static IReadOnlyList<object> Range(ScriptArguments a)
    {
        decimal from = a.Number(0);
        decimal to = a.Number(1);

        if (from != decimal.Truncate(from) || to != decimal.Truncate(to))
        {
            throw a.Error(
                $"from and to must be whole numbers, not {ScriptValue.ToText(from)} and {ScriptValue.ToText(to)}");
        }

        if (to - from + 1 > MaxRangeLength)
        {
            throw a.Error($"a range has at most {MaxRangeLength} numbers, not {ScriptValue.ToText(to - from + 1)}");
        }

        List<object> numbers = [];

        for (decimal number = from; number <= to; number++)
        {
            numbers.Add(number);
        }

        return numbers.AsReadOnly();
    }

    /// <summary>
    ///     Runs another script. An error in it is reported at this call, with its place in the other script.
    /// </summary>
    private static async Task<object> IncludeAsync(Func<string, Task> includeAsync, ScriptArguments a)
    {
        string name = a.Text(0).Trim();

        try
        {
            await includeAsync(name);
        }
        catch (ScriptException ex)
        {
            throw a.Error($"in {name}, line {ex.Line}, column {ex.Column}: {ex.Message}");
        }

        return ScriptValue.Nothing;
    }

    /// <summary>
    ///     Argument 1 as the name of a global variable: a text that is not empty.
    /// </summary>
    private static string GlobalName(ScriptArguments a)
    {
        if (a.Value(0) is not string name)
        {
            throw a.Error($"the name must be a text, not {ScriptValue.Describe(a.Value(0))}");
        }

        if (name.Trim().Length == 0)
        {
            throw a.Error("the name can't be empty");
        }

        return name.Trim();
    }

    /// <summary>
    ///     The value of a global variable, or the default (argument 2) when it was never set.
    /// </summary>
    private static object GetGlobal(IScriptVariableStore globals, ScriptArguments a)
    {
        string name = GlobalName(a);

        if (globals.TryGet(name, out object? value))
        {
            return value;
        }

        return a.Count > 1
            ? a.Value(1)
            : throw a.Error($"there is no global variable '{name}'; global.get(\"{name}\", value) gives a value then");
    }

    private static int ToTimes(ScriptArguments a)
    {
        if (a.Count < 2)
        {
            return 1;
        }

        decimal times = a.Number(1);

        if (times < 1 || times > MaxPressTimes || times != decimal.Truncate(times))
        {
            throw a.Error($"the times must be a whole number from 1 to {MaxPressTimes}, not {times}");
        }

        return (int)times;
    }

    /// <summary>
    ///     Converts a text such as "12.5" to a number; a number is returned as it is.
    /// </summary>
    private static decimal ToNumber(ScriptArguments a)
    {
        string text = a.Text(0).Trim();

        if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal number))
        {
            throw a.Error($"'{text}' is not a number");
        }

        return number;
    }
}
