using System.Windows.Forms;
using CincoVertice.Common.WinApi.Helpers;
using Xunit;

namespace CincoVertice.Common.WinApi.Tests.Helpers;

/// <summary>With a real window, shown for a moment, with a title no other window has.</summary>
public class WindowFinderTests
{
    private readonly string _title = "Window finder test " + Guid.NewGuid().ToString("N");

    [Fact]
    public void FindWindowByTitle_FindsAWindowShown_ByAPartOfItsTitle_IgnoringCase()
    {
        // Arrange
        using var form = new Form { Text = _title, ShowInTaskbar = false };
        form.Show();
        Application.DoEvents();

        // Act
        nint found = WindowHelper.FindWindowByTitle(_title[^20..].ToUpperInvariant());

        // Assert
        Assert.Equal(form.Handle, found);
        Assert.Equal(_title, WindowHelper.GetWindowTitle(found));
    }

    [Fact]
    public void FindWindowByTitle_LeavesOutHiddenWindows()
    {
        // Arrange
        using var form = new Form { Text = _title, ShowInTaskbar = false };
        form.Show();
        form.Hide();
        Application.DoEvents();

        // Act
        nint found = WindowHelper.FindWindowByTitle(_title);

        // Assert
        Assert.Equal(0, found);
    }
}
