namespace CincoVertice.Common.Application.Scripting.Models;

/// <summary>What window.hide(), show(), minimize(), maximize(), restore() and close() do to a window.</summary>
public enum ScriptWindowChange
{
    /// <summary>Not shown, nor on the taskbar, until shown again.</summary>
    Hide,

    /// <summary>Shown again as it was before it was hidden, without taking the focus.</summary>
    Show,

    Minimize,

    Maximize,

    /// <summary>Neither minimized nor maximized.</summary>
    Restore,

    /// <summary>Asked to close, as its X does: the program may ask to save first.</summary>
    Close,
}
