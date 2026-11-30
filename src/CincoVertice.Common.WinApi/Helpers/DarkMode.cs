using CincoVertice.Common.WinApi.Libs;
using CincoVertice.Common.WinApi.Libs.Enums;
using System.Security;
using Microsoft.Win32;

namespace CincoVertice.Common.WinApi.Helpers;

/// <summary>
///     Windows' dark mode for apps, which the user chooses in Settings, Personalization, Colors; and what of a window
///     Windows itself draws dark: its title bar and its scroll bars. The rest is up to the app's colors.
/// </summary>
public static class DarkMode
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    // A list view's column header window
    private const uint LVM_GETHEADER = 0x101F;

    /// <summary>Whether the user chose dark for apps; false when Windows doesn't say, as before Windows 10.</summary>
    public static bool IsOn()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);

            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>
    ///     Draws a window's title bar dark or light, at once even when it's shown; does nothing where Windows can't.
    /// </summary>
    public static void UseDarkTitleBar(nint window, bool isDark)
    {
        int value = isDark ? 1 : 0;
        Dwmapi.DwmSetWindowAttribute(
            window,
            (int)DwmWindowAttribute.DWMWA_USE_IMMERSIVE_DARK_MODE,
            ref value,
            sizeof(int));

        // Windows draws the title bar again only when the frame changes
        User32.SetWindowPos(
            window,
            0,
            0,
            0,
            0,
            0,
            User32.SetWindowPosFlags.SWP_FRAMECHANGED
            | User32.SetWindowPosFlags.SWP_NOMOVE
            | User32.SetWindowPosFlags.SWP_NOSIZE
            | User32.SetWindowPosFlags.SWP_NOZORDER
            | User32.SetWindowPosFlags.SWP_NOACTIVATE
            | User32.SetWindowPosFlags.SWP_NOOWNERZORDER);
    }

    /// <summary>Draws a control's scroll bars dark or light, as Explorer does.</summary>
    public static void UseDarkScrollBars(nint control, bool isDark)
    {
        UxTheme.SetWindowTheme(control, isDark ? "DarkMode_Explorer" : "Explorer", null);
    }

    /// <summary>
    ///     Draws a list view's scroll bars and its column header dark or light, all of the header: past its last
    ///     column too, which an owner-drawn header leaves to Windows.
    /// </summary>
    public static void UseDarkListView(nint listView, bool isDark)
    {
        // The file dialogs' theme: dark, Explorer's and ItemsView's draw the columns' lines under the last row
        UxTheme.SetWindowTheme(listView, isDark ? "DarkMode_CFD" : "ItemsView", null);

        nint header = User32.SendMessage(listView, LVM_GETHEADER, 0, 0);

        if (header != 0)
        {
            UxTheme.SetWindowTheme(header, isDark ? "DarkMode_ItemsView" : "ItemsView", null);
        }
    }
}
