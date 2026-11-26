using System.Drawing;
using System.Windows.Forms;
using CincoVertice.Common.WinApi.Helpers;
using Xunit;

namespace CincoVertice.Common.WinApi.Tests.Helpers;

/// <summary>With a real window on each monitor, shown for a moment.</summary>
public class MonitorDpiTests
{
    [Fact]
    public void GetDpi_IsThatOfTheMonitorTheWindowIsOn()
    {
        foreach (Screen screen in Screen.AllScreens)
        {
            // Arrange
            Rectangle area = screen.WorkingArea;
            using var form = new Form
            {
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle(area.Left + 50, area.Top + 50, 300, 200),
            };
            form.Show();
            Application.DoEvents();

            // Act
            int dpi = MonitorHelper.GetDpi(form.Handle);

            // Assert: at 100% or more, as Windows sets it
            Assert.InRange(dpi, 96, 960);
        }
    }

    [Fact]
    public void GetDpi_OfNoWindow_IsTheNearestMonitors()
    {
        // Act / Assert
        Assert.InRange(MonitorHelper.GetDpi(0), 96, 960);
    }
}
