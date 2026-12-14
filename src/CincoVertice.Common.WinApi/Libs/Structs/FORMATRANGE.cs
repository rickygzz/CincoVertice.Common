using System.Runtime.InteropServices;

namespace CincoVertice.Common.WinApi.Libs.Structs;

/// <summary>
///     What a rich edit control draws with EM_FORMATRANGE, as to print a page: on which device, in which rectangle of
///     the page, and from which character. Rectangles are in twips, 1440 an inch, from the device's origin.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct FORMATRANGE
{
    /// <summary>The device drawn on.</summary>
    public nint Hdc;

    /// <summary>The device the text is laid out for; the same one to print.</summary>
    public nint HdcTarget;

    /// <summary>Where the text goes on the page.</summary>
    public RECT Rc;

    /// <summary>The whole page.</summary>
    public RECT RcPage;

    /// <summary>The characters to draw, from the first not drawn yet.</summary>
    public CHARRANGE Chrg;
}
