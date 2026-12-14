using System.Drawing;

namespace CincoVertice.Common.Utils.Highlighting;

/// <summary>
///     The color of each kind of code, light as Visual Studio's and dark as Visual Studio Code's dark theme, so every
///     editor, page and export colors code alike.
/// </summary>
public static class CodeColors
{
    public static Color Of(CodeSpanKind kind, bool isDark) => isDark ? DarkOf(kind) : LightOf(kind);

    private static Color LightOf(CodeSpanKind kind) => kind switch
    {
        CodeSpanKind.Comment => Color.FromArgb(0, 128, 0),
        CodeSpanKind.Keyword => Color.FromArgb(0, 0, 255),
        CodeSpanKind.Text => Color.FromArgb(163, 21, 21),
        CodeSpanKind.Number => Color.FromArgb(9, 134, 88),
        CodeSpanKind.Function => Color.FromArgb(116, 83, 31),
        CodeSpanKind.Key => Color.FromArgb(4, 81, 165),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private static Color DarkOf(CodeSpanKind kind) => kind switch
    {
        CodeSpanKind.Comment => Color.FromArgb(106, 153, 85),
        CodeSpanKind.Keyword => Color.FromArgb(86, 156, 214),
        CodeSpanKind.Text => Color.FromArgb(206, 145, 120),
        CodeSpanKind.Number => Color.FromArgb(181, 206, 168),
        CodeSpanKind.Function => Color.FromArgb(220, 220, 170),
        CodeSpanKind.Key => Color.FromArgb(156, 220, 254),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}
