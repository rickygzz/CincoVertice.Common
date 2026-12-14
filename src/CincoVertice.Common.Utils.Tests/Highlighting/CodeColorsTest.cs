using System.Drawing;
using CincoVertice.Common.Utils.Highlighting;
using Xunit;

namespace CincoVertice.Common.Utils.Tests.Highlighting;

public sealed class CodeColorsTest
{
    [Fact]
    public void EveryKind_HasItsOwnColor_LightAndDark()
    {
        foreach (bool isDark in new[] { false, true })
        {
            // Act
            Color[] colors = [.. Enum.GetValues<CodeSpanKind>().Select(kind => CodeColors.Of(kind, isDark))];

            // Assert
            Assert.Equal(colors.Length, colors.Distinct().Count());
        }
    }

    [Fact]
    public void Light_IsAsVisualStudio_AndDark_AsVisualStudioCode()
    {
        // Act & Assert
        Assert.Equal(Color.FromArgb(0, 128, 0), CodeColors.Of(CodeSpanKind.Comment, isDark: false));
        Assert.Equal(Color.FromArgb(106, 153, 85), CodeColors.Of(CodeSpanKind.Comment, isDark: true));
    }
}
