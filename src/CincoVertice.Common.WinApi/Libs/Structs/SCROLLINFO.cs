using System.Runtime.InteropServices;

namespace CincoVertice.Common.WinApi.Libs.Structs;

/// <summary>
///     The SCROLLINFO structure: a scroll bar's range, page and position. The furthest it scrolls to is
///     <see cref="Max" /> less a page, plus one.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct SCROLLINFO
{
    /// <summary>The structure's size in bytes, set before the call.</summary>
    public uint Size;

    /// <summary>What to read: User32.SIF_RANGE, User32.SIF_PAGE.</summary>
    public uint Mask;

    public int Min;

    public int Max;

    public uint Page;

    public int Position;

    public int TrackPosition;
}
