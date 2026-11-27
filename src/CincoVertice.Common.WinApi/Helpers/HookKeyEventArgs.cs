namespace CincoVertice.Common.WinApi.Helpers;

/// <summary>A key going down, as <see cref="InputHook"/> sees it, before the program it's meant for.</summary>
/// <param name="key">Its virtual key code.</param>
/// <param name="isInjected">Sent by a program (SendInput), not typed: e.g. what this app types itself.</param>
public sealed class HookKeyEventArgs(Keys key, bool isInjected) : EventArgs
{
    public Keys Key { get; } = key;

    public bool IsInjected { get; } = isInjected;

    /// <summary>Set to true to keep the key from the program; it's then as if it were never pressed.</summary>
    public bool Handled { get; set; }
}
