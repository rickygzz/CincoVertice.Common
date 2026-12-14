using System.Runtime.InteropServices;

namespace CincoVertice.Common.WinApi.Libs.Structs;

/// <summary>A range of characters in a rich edit control, as EM_FORMATRANGE takes it.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct CHARRANGE
{
    /// <summary>The first character.</summary>
    public int CpMin;

    /// <summary>The character after the last; -1 for the end of the text.</summary>
    public int CpMax;
}
