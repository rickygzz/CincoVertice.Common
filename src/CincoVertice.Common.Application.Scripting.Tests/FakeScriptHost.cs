using System.Drawing;
using CincoVertice.Common.Application.Scripting.Interfaces;
using CincoVertice.Common.Application.Scripting.Models;

namespace CincoVertice.Common.Application.Scripting.Tests;

/// <summary>
///     Records what a script asks the desktop to do. ask() and confirm() take their answers from queues;
///     a null answer to ask() means the user cancelled.
/// </summary>
internal sealed class FakeScriptHost : IScriptHost
{
    public Queue<string?> Answers { get; } = new();

    public Queue<bool> Confirmations { get; } = new();

    public string Clipboard { get; set; } = string.Empty;

    /// <summary>Each call as text, e.g. "say: Hello" or "open: https://example.com".</summary>
    public List<string> Calls { get; } = [];

    public Task<string?> AskAsync(string prompt, string defaultText)
    {
        Calls.Add($"ask: {prompt} [{defaultText}]");

        return Task.FromResult(Answers.Dequeue());
    }

    /// <summary>The answers form() gets; null means the user cancelled.</summary>
    public Queue<IReadOnlyList<string>?> FormAnswers { get; } = new();

    // A list field shows as Prompt={a, b}, or Prompt={a, b} b with an item to select; a text field as Prompt=default
    public Task<IReadOnlyList<string>?> FormAsync(string title, IReadOnlyList<FormFieldModel> fields)
    {
        var shown = fields.Select(f => f.Choices is null
            ? $"{f.Prompt}={f.DefaultText}"
            : $"{f.Prompt}={{{string.Join(", ", f.Choices)}}}{(f.DefaultText.Length > 0 ? " " + f.DefaultText : "")}");
        Calls.Add($"form: {title} [{string.Join(" | ", shown)}]");

        return Task.FromResult(FormAnswers.Dequeue());
    }

    public Task SayAsync(string text)
    {
        Calls.Add($"say: {text}");

        return Task.CompletedTask;
    }

    public Task<bool> ConfirmAsync(string question)
    {
        Calls.Add($"confirm: {question}");

        return Task.FromResult(Confirmations.Dequeue());
    }

    /// <summary>When set, Open() throws it, like a file that does not exist.</summary>
    public Exception? OpenFailure { get; set; }

    public void Open(string target)
    {
        if (OpenFailure is not null)
        {
            throw OpenFailure;
        }

        Calls.Add($"open: {target}");
    }

    public void Run(string program, string arguments)
    {
        Calls.Add($"run: {program} [{arguments}]");

        if (WindowOfRun is not null)
        {
            Windows.Add(WindowOfRun);
        }
    }

    public string GetClipboard() => Clipboard;

    public void SetClipboard(string text) => Calls.Add($"copy: {text}");

    public Task TypeAsync(string text)
    {
        Calls.Add($"type: {text}");

        return Task.CompletedTask;
    }

    public Task PasteTextAsync(string text)
    {
        Calls.Add($"paste: {text}");

        return Task.CompletedTask;
    }

    public Task PressAsync(string keys, int times)
    {
        if (keys == "Foo")
        {
            throw new ArgumentException("'Foo' is not a key.");
        }

        Calls.Add($"press: {keys} [{times}]");

        return Task.CompletedTask;
    }

    public string ActiveWindowTitle { get; set; } = string.Empty;

    public string GetActiveWindowTitle() => ActiveWindowTitle;

    /// <summary>How many zones there are; a higher one throws, as the app does.</summary>
    public int ZoneCount { get; set; } = 3;

    public void MoveActiveWindowToZone(int zone)
    {
        if (zone > ZoneCount)
        {
            throw new ArgumentException($"there's no zone {zone}: there are {ZoneCount}.");
        }

        Calls.Add($"tozone: {zone}");
    }

    public void MoveActiveWindowToPointer()
    {
        if (ActiveWindowTitle.Length == 0)
        {
            throw new ArgumentException("There's no window to move.");
        }

        Calls.Add("tomouse");
    }

    public Task WaitAsync(int milliseconds)
    {
        Calls.Add($"wait: {milliseconds}");
        OnWait?.Invoke();

        return Task.CompletedTask;
    }

    /// <summary>What each measure of the load gives, in turn; once empty, the computer is quiet (0% and 0%).</summary>
    public Queue<SystemLoadModel> Loads { get; } = new();

    /// <summary>How many times the load was measured, and so how long system.waitidle waited.</summary>
    public int LoadMeasures { get; private set; }

    public Task<SystemLoadModel> MeasureLoadAsync(int milliseconds)
    {
        LoadMeasures++;

        return Task.FromResult(Loads.Count > 0 ? Loads.Dequeue() : new SystemLoadModel(0, 0));
    }

    public void Notify(string text) => Calls.Add($"notify: {text}");

    public DateTime Now { get; set; } = new(2026, 11, 15, 14, 30, 5);

    /// <summary>The titles of the windows open; activate() finds one by a part of it, ignoring case.</summary>
    public List<string> Windows { get; } = [];

    /// <summary>The title of the window run() opens, as if the program had started; null for none.</summary>
    public string? WindowOfRun { get; set; }

    public bool ActivateWindow(string titlePart)
    {
        string? window = Windows.FirstOrDefault(title => title.Contains(titlePart, StringComparison.OrdinalIgnoreCase));

        if (window is not null)
        {
            Calls.Add($"activate: {window}");
        }

        return window is not null;
    }

    /// <summary>The files there are, by path; a missing one can't be read.</summary>
    public Dictionary<string, string> Files { get; } = [];

    public string ReadFile(string path) =>
        Files.TryGetValue(path, out string? text) ? text : throw new FileNotFoundException($"Could not find '{path}'.");

    public void WriteFile(string path, string text) => Files[path] = text;

    public void AppendFile(string path, string text) =>
        Files[path] = Files.GetValueOrDefault(path, string.Empty) + text;

    public bool FileExists(string path) => Files.ContainsKey(path);

    /// <summary>Whether the active window is on top; with no active window title, there's no window.</summary>
    public bool IsActiveWindowOnTop { get; set; }

    public bool SetActiveWindowOnTop(bool? isOnTop)
    {
        if (ActiveWindowTitle.Length == 0)
        {
            throw new ArgumentException("there's no window to keep on top.");
        }

        IsActiveWindowOnTop = isOnTop ?? !IsActiveWindowOnTop;
        Calls.Add($"ontop: {IsActiveWindowOnTop}");

        return IsActiveWindowOnTop;
    }

    /// <summary>The windows by number, in the order process.windows() gives them; a closed one is left out.</summary>
    public Dictionary<long, FakeWindow> NumberedWindows { get; } = [];

    /// <summary>The number window.active() gives.</summary>
    public long ActiveWindow { get; set; }

    public bool IsProcessRunning(string processName) =>
        NumberedWindows.Values.Any(window => Is(window, processName));

    public IReadOnlyList<long> GetProcessWindows(string processName) =>
        [.. NumberedWindows.Where(pair => Is(pair.Value, processName)).Select(pair => pair.Key)];

    public long FindWindow(string titlePart) => NumberedWindows
        .FirstOrDefault(pair => pair.Value.Title.Contains(titlePart, StringComparison.OrdinalIgnoreCase)).Key;

    public long GetActiveWindow() => ActiveWindow;

    public ScriptWindowState GetWindowState(long window) =>
        NumberedWindows.TryGetValue(window, out FakeWindow? shown) ? shown.State : ScriptWindowState.Closed;

    public Task<bool> ChangeWindowAsync(long window, ScriptWindowChange change) =>
        Task.FromResult(ChangeWindow(window, change));

    private bool ChangeWindow(long window, ScriptWindowChange change)
    {
        if (!NumberedWindows.TryGetValue(window, out FakeWindow? changed))
        {
            return false;
        }

        Calls.Add($"{change.ToString().ToLowerInvariant()}: {window}");

        switch (change)
        {
            case ScriptWindowChange.Close:
                NumberedWindows.Remove(window);
                break;
            case ScriptWindowChange.Hide:
                changed.State = ScriptWindowState.Hidden;
                break;
            case ScriptWindowChange.Show:
                changed.State = ScriptWindowState.Normal;
                break;
            case ScriptWindowChange.Minimize:
                changed.State = ScriptWindowState.Minimized;
                break;
            case ScriptWindowChange.Maximize:
                changed.State = ScriptWindowState.Maximized;
                break;
            default:
                changed.State = ScriptWindowState.Normal;
                break;
        }

        return true;
    }

    public bool ActivateWindow(long window)
    {
        if (!NumberedWindows.TryGetValue(window, out FakeWindow? activated))
        {
            return false;
        }

        activated.State = ScriptWindowState.Normal;
        ActiveWindow = window;
        Calls.Add($"activate: {window}");

        return true;
    }

    public string GetWindowTitle(long window) =>
        NumberedWindows.TryGetValue(window, out FakeWindow? shown) ? shown.Title : string.Empty;

    public bool SetWindowOnTop(long window, bool? isOnTop)
    {
        if (!NumberedWindows.TryGetValue(window, out FakeWindow? changed))
        {
            throw new ArgumentException("the window is closed.");
        }

        changed.IsOnTop = isOnTop ?? !changed.IsOnTop;
        Calls.Add($"ontop: {window} {changed.IsOnTop}");

        return changed.IsOnTop;
    }

    /// <summary>Run at each wait, e.g. to open a window a script waits for.</summary>
    public Action? OnWait { get; set; }

    public Point MousePosition { get; set; } = new(10, 20);

    public Point GetMousePosition() => MousePosition;

    public void MoveMouse(Point point)
    {
        MousePosition = point;
        Calls.Add($"mouse: {point.X}, {point.Y}");
    }

    public void PressMouseButton(ScriptMouseButton button, bool isDown) =>
        Calls.Add($"{(isDown ? "down" : "up")}: {button.ToString().ToLowerInvariant()}");

    public void ScrollMouse(int notches) => Calls.Add($"scroll: {notches}");

    public Rectangle? GetWindowBounds(long window) =>
        NumberedWindows.TryGetValue(window, out FakeWindow? shown) ? shown.Bounds : null;

    public void SetWindowBounds(long window, Rectangle bounds)
    {
        if (!NumberedWindows.TryGetValue(window, out FakeWindow? changed))
        {
            throw new ArgumentException("the window is closed.");
        }

        changed.Bounds = bounds;
        Calls.Add($"bounds: {window} {bounds.X}, {bounds.Y}, {bounds.Width}, {bounds.Height}");
    }

    public IReadOnlyList<long> GetWindows() => [.. NumberedWindows.Keys];

    public string GetWindowProcess(long window) =>
        NumberedWindows.TryGetValue(window, out FakeWindow? shown) ? shown.Process : string.Empty;

    public int EndProcesses(string processName)
    {
        List<long> ended = [.. NumberedWindows.Where(pair => Is(pair.Value, processName)).Select(pair => pair.Key)];

        ended.ForEach(window => NumberedWindows.Remove(window));
        Calls.Add($"end: {processName}");

        return ended.Count;
    }

    /// <summary>The exit code runwait gives; null to have the program run too long.</summary>
    public int? ExitCode { get; set; } = 0;

    public Task<int> RunAndWaitAsync(string program, string arguments, int milliseconds)
    {
        Calls.Add($"runwait: {program} [{arguments}] {milliseconds}");

        return ExitCode is int code ? Task.FromResult(code) : throw new TimeoutException();
    }


    public HashSet<string> Folders { get; } = new(StringComparer.OrdinalIgnoreCase);

    public void CopyFile(string from, string to, bool replace) => CopyOrMove("copy", from, to, replace);

    public void MoveFile(string from, string to, bool replace) => CopyOrMove("move", from, to, replace);

    public void DeleteFile(string path)
    {
        if (!Files.Remove(path))
        {
            throw new FileNotFoundException($"Could not find file '{path}'.");
        }

        Calls.Add($"delete: {path}");
    }

    public bool FolderExists(string path) => Folders.Contains(path);

    public void CreateFolder(string path)
    {
        Folders.Add(path);
        Calls.Add($"create: {path}");
    }

    public IReadOnlyList<string> GetFiles(string folder, string pattern)
    {
        Calls.Add($"files: {folder} [{pattern}]");

        return [.. Files.Keys.Where(file => file.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase)).Order()];
    }

    public IReadOnlyList<string> GetFolders(string folder) =>
        [.. Folders.Where(path => path.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase)).Order()];

    /// <summary>What the path dialogs give, in turn; null means the user cancelled.</summary>
    public Queue<string?> Paths { get; } = new();

    public Task<string?> ChoosePathAsync(ScriptPathDialog dialog, string title, string value)
    {
        Calls.Add($"{dialog}: {title} [{value}]");

        return Task.FromResult(Paths.Dequeue());
    }

    private void CopyOrMove(string what, string from, string to, bool replace)
    {
        if (!Files.TryGetValue(from, out string? text))
        {
            throw new FileNotFoundException($"Could not find file '{from}'.");
        }

        if (!replace && Files.ContainsKey(to))
        {
            throw new IOException($"The file '{to}' already exists.");
        }

        if (what == "move")
        {
            Files.Remove(from);
        }

        Files[to] = text;
        Calls.Add($"{what}: {from} -> {to}");
    }

    private static bool Is(FakeWindow window, string processName) =>
        string.Equals(window.Process, processName, StringComparison.OrdinalIgnoreCase);
}
