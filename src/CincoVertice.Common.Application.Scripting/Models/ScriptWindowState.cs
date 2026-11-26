namespace CincoVertice.Common.Application.Scripting.Models;

/// <summary>How a window is, for window.state(), which writes it in small letters.</summary>
public enum ScriptWindowState
{
    /// <summary>No longer there: its program closed it, or ended.</summary>
    Closed,

    /// <summary>There, but not shown, nor on the taskbar: window.hide() did it, or its program.</summary>
    Hidden,

    Minimized,

    Maximized,

    /// <summary>Shown, neither minimized nor maximized.</summary>
    Normal,
}
