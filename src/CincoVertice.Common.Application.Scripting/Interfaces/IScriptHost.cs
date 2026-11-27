using System.Drawing;
using CincoVertice.Common.Application.Scripting.Models;

namespace CincoVertice.Common.Application.Scripting.Interfaces;

/// <summary>
///     What scripts can do on the desktop. Implemented by the UI, so the language can be tested without it.
///     Methods are called on the thread that runs the script.
/// </summary>
public interface IScriptHost
{
    /// <summary>Asks the user for a text.</summary>
    /// <returns>The text entered, or null when the user cancels.</returns>
    Task<string?> AskAsync(string prompt, string defaultText);

    /// <summary>Asks several things in one dialog: a text box, or a fixed list to pick from, per field.</summary>
    /// <param name="title">Shown at the top of the dialog.</param>
    /// <param name="fields">One per box, at least one.</param>
    /// <returns>The text entered or the item picked, one per field, or null when the user cancels.</returns>
    Task<IReadOnlyList<string>?> FormAsync(string title, IReadOnlyList<FormFieldModel> fields);

    /// <summary>Shows a message and waits until the user closes it.</summary>
    Task SayAsync(string text);

    /// <summary>Asks a yes/no question.</summary>
    /// <returns>True for yes.</returns>
    Task<bool> ConfirmAsync(string question);

    /// <summary>Opens a web address, file or folder in its default program.</summary>
    void Open(string target);

    /// <summary>Starts a program.</summary>
    void Run(string program, string arguments);

    /// <summary>The text in the clipboard, or empty when it has none.</summary>
    string GetClipboard();

    void SetClipboard(string text);

    /// <summary>Types text into the active window, as if from the keyboard.</summary>
    Task TypeAsync(string text);

    /// <summary>
    ///     Pastes text into the active window with Ctrl+V, as plain text, then puts back what the clipboard held.
    /// </summary>
    Task PasteTextAsync(string text);

    /// <summary>Presses keys in the active window, such as "Ctrl+V" or "Enter".</summary>
    /// <param name="keys">The keys, written as in hotkeys.cfg; a key without modifiers is allowed.</param>
    /// <param name="times">How many times to press them, at least 1.</param>
    /// <exception cref="ArgumentException">The keys can't be read; the message says why.</exception>
    Task PressAsync(string keys, int times);

    /// <summary>The title of the window the user works in; empty when there is none or it has no title.</summary>
    string GetActiveWindowTitle();

    /// <summary>
    ///     Brings to the front the window whose title has the text, ignoring case: of those the user can switch to, the
    ///     one used last. Restored when minimized.
    /// </summary>
    /// <returns>Whether there was one.</returns>
    bool ActivateWindow(string titlePart);

    /// <summary>Keeps the window the user works in on top of the others, or no longer.</summary>
    /// <param name="isOnTop">Which; null to switch it.</param>
    /// <returns>Whether it is on top afterwards.</returns>
    /// <exception cref="ArgumentException">No window to change, or Windows refused; the message says why.</exception>
    bool SetActiveWindowOnTop(bool? isOnTop);

    /// <summary>Whether a program with the name, as "notepad" or "notepad.exe", ignoring case, is running.</summary>
    bool IsProcessRunning(string processName);

    /// <summary>
    ///     The windows of the programs running with the name, as "notepad" or "notepad.exe", ignoring case: first those
    ///     the user can switch to, the one used last first, then those hidden.
    /// </summary>
    /// <returns>Each window's number, a handle that stays the same until it closes; empty for none.</returns>
    IReadOnlyList<long> GetProcessWindows(string processName);

    /// <summary>
    ///     The window whose title has the text, ignoring case: as <see cref="ActivateWindow(string)"/> finds it, or
    ///     else a hidden one.
    /// </summary>
    /// <returns>Its number, or 0 for none.</returns>
    long FindWindow(string titlePart);

    /// <summary>The number of the window the user works in, or 0 for none.</summary>
    long GetActiveWindow();

    ScriptWindowState GetWindowState(long window);

    /// <summary>
    ///     Hides, shows, minimizes, maximizes, restores or closes the window. Waits a little for its program to do it,
    ///     so the state read next is the new one, but never for a program that doesn't respond, nor for one closing.
    /// </summary>
    /// <returns>False when the window is closed, or Windows refused.</returns>
    Task<bool> ChangeWindowAsync(long window, ScriptWindowChange change);

    /// <summary>Makes the window the one the user works in: shown, restored when minimized, in front.</summary>
    /// <returns>Whether it is in front afterwards: false when it's closed.</returns>
    bool ActivateWindow(long window);

    /// <returns>The window's title; empty when it has none or is closed.</returns>
    string GetWindowTitle(long window);

    /// <summary>Keeps the window on top of the others, or no longer.</summary>
    /// <param name="isOnTop">Which; null to switch it.</param>
    /// <returns>Whether it is on top afterwards.</returns>
    /// <exception cref="ArgumentException">The window is closed, or Windows refused; the message says why.</exception>
    bool SetWindowOnTop(long window, bool? isOnTop);

    /// <summary>Moves the window the user works in to one of the window zones of its monitor.</summary>
    /// <param name="zone">Which, from 1.</param>
    /// <exception cref="ArgumentException">
    ///     There's no such zone, or no window to move; the message says why.
    /// </exception>
    void MoveActiveWindowToZone(int zone);

    /// <summary>
    ///     Moves the window the user works in to the monitor the mouse pointer is on, at the same place in it; nothing
    ///     when it's there already.
    /// </summary>
    /// <exception cref="ArgumentException">No window to move, or Windows refused; the message says why.</exception>
    void MoveActiveWindowToPointer();

    Task WaitAsync(int milliseconds);

    /// <summary>Measures how busy the computer is over the next milliseconds, which it waits.</summary>
    Task<SystemLoadModel> MeasureLoadAsync(int milliseconds);

    /// <summary>Shows a notification that does not wait for the user.</summary>
    void Notify(string text);

    /// <summary>The date and time now, local.</summary>
    DateTime Now { get; }

    /// <summary>Reads a text file, as its byte order mark says, else as UTF-8.</summary>
    /// <param name="path">A full path, or one in the scripts folder; %VARIABLES% are expanded.</param>
    /// <exception cref="IOException">It can't be read; the message says why.</exception>
    /// <exception cref="UnauthorizedAccessException">The user may not read it.</exception>
    string ReadFile(string path);

    /// <summary>Writes a text file as UTF-8, replacing it, all at once: a failure leaves the old one.</summary>
    /// <param name="path">As for <see cref="ReadFile"/>; its folder must exist.</param>
    /// <exception cref="IOException">It can't be written; the message says why.</exception>
    /// <exception cref="UnauthorizedAccessException">The user may not write it.</exception>
    void WriteFile(string path, string text);

    /// <summary>Adds text at the end of a text file, as UTF-8; a file that isn't there is created.</summary>
    /// <param name="path">As for <see cref="ReadFile"/>; its folder must exist.</param>
    /// <exception cref="IOException">It can't be written; the message says why.</exception>
    /// <exception cref="UnauthorizedAccessException">The user may not write it.</exception>
    void AppendFile(string path, string text);

    /// <summary>Whether there's a file at the path; a folder isn't one.</summary>
    /// <param name="path">As for <see cref="ReadFile"/>.</param>
    bool FileExists(string path);

    // Mouse, windows' places and sizes: in screen pixels, the same on every monitor whatever its scaling

    /// <summary>Where the mouse pointer is.</summary>
    Point GetMousePosition();

    /// <summary>Puts the mouse pointer at the point.</summary>
    void MoveMouse(Point point);

    /// <summary>Presses a mouse button where the pointer is, or lets it go.</summary>
    void PressMouseButton(ScriptMouseButton button, bool isDown);

    /// <summary>Turns the mouse wheel under the pointer: up (away from the user) for a positive number.</summary>
    /// <param name="notches">How many of the wheel's steps.</param>
    void ScrollMouse(int notches);

    /// <summary>Where the window is and how large, as the user sees it, without invisible borders.</summary>
    /// <returns>Null when it's closed.</returns>
    Rectangle? GetWindowBounds(long window);

    /// <summary>Moves and sizes the window so that what the user sees of it fills the bounds; restored first.</summary>
    /// <exception cref="ArgumentException">The window is closed, or Windows refused; the message says why.</exception>
    void SetWindowBounds(long window, Rectangle bounds);

    /// <summary>The windows the user can switch to, from the one in front.</summary>
    IReadOnlyList<long> GetWindows();

    /// <summary>The name of the window's program, as "notepad"; empty when it's closed.</summary>
    string GetWindowProcess(long window);

    /// <summary>Ends every program running with the name at once, without asking it to save.</summary>
    /// <returns>How many were ended.</returns>
    int EndProcesses(string processName);

    /// <summary>Starts a program and waits for it to end.</summary>
    /// <returns>Its exit code.</returns>
    /// <exception cref="TimeoutException">It's still running after the milliseconds; it's left running.</exception>
    Task<int> RunAndWaitAsync(string program, string arguments, int milliseconds);

    /// <summary>Copies a file.</summary>
    /// <param name="from">As for <see cref="ReadFile"/>.</param>
    /// <param name="to">As for <see cref="ReadFile"/>: the new file's path, whose folder must exist.</param>
    /// <param name="replace">True to replace a file that's there; else that's an error.</param>
    /// <exception cref="IOException">It can't be copied; the message says why.</exception>
    /// <exception cref="UnauthorizedAccessException">The user may not.</exception>
    void CopyFile(string from, string to, bool replace);

    /// <summary>Moves or renames a file, as <see cref="CopyFile"/> copies it.</summary>
    void MoveFile(string from, string to, bool replace);

    /// <summary>Moves a file to the Recycle Bin, where the user can still get it back.</summary>
    /// <exception cref="IOException">It's not there, or can't be deleted; the message says why.</exception>
    void DeleteFile(string path);

    /// <param name="path">As for <see cref="ReadFile"/>.</param>
    bool FolderExists(string path);

    /// <summary>Creates the folder, and those it's in; nothing when it exists.</summary>
    void CreateFolder(string path);

    /// <summary>The full paths of the folder's files whose names match the pattern, as "*.txt", in name order.</summary>
    /// <exception cref="IOException">The folder isn't there; the message says so.</exception>
    IReadOnlyList<string> GetFiles(string folder, string pattern);

    /// <summary>The full paths of the folders in the folder, in name order.</summary>
    IReadOnlyList<string> GetFolders(string folder);

    /// <summary>Asks for a file to open or save, or a folder.</summary>
    /// <param name="value">For a file to open, the pattern of the files shown, as "*.txt"; to save, the name to start with.</param>
    /// <returns>The full path chosen; null when the user cancels.</returns>
    Task<string?> ChoosePathAsync(ScriptPathDialog dialog, string title, string value);
}
