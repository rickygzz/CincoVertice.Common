using System.Windows.Forms;
using CincoVertice.Common.WinApi.Helpers;
using Xunit;

namespace CincoVertice.Common.WinApi.Tests.Helpers;

/// <summary>With a real window, shown for a moment.</summary>
public class WindowTopMostTests
{
    [Fact]
    public void SetTopMost_KeepsAWindowOnTop_AndNoLonger()
    {
        // Arrange
        using var form = new Form { ShowInTaskbar = false };
        form.Show();
        Application.DoEvents();
        bool before = WindowHelper.IsTopMost(form.Handle);

        // Act
        bool setOn = WindowHelper.SetTopMost(form.Handle, true);
        bool on = WindowHelper.IsTopMost(form.Handle);
        bool setOff = WindowHelper.SetTopMost(form.Handle, false);
        bool off = WindowHelper.IsTopMost(form.Handle);

        // Assert
        Assert.False(before);
        Assert.True(setOn);
        Assert.True(on);
        Assert.True(setOff);
        Assert.False(off);
    }
}
