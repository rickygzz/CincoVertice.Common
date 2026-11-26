using System.Runtime.InteropServices;

namespace CincoVertice.Common.WinApi.Libs;

public static partial class Shcore
{
    /// <summary>The DPI Windows scales a monitor's windows to: 96 at 100%, 120 at 125%.</summary>
    public const int MDT_EFFECTIVE_DPI = 0;

    /// <summary>
    ///     A monitor's DPI. In a process that is only system DPI aware it gives the system DPI for every monitor, unless
    ///     the thread is per-monitor aware (DpiAwarenessScope.PerMonitorV2()).
    ///     <para>HRESULT GetDpiForMonitor(HMONITOR hmonitor, MONITOR_DPI_TYPE dpiType, UINT *dpiX, UINT *dpiY)</para>
    /// </summary>
    /// <returns>0 (S_OK) when it worked; an HRESULT error code otherwise.</returns>
    [LibraryImport("shcore.dll")]
    public static partial int GetDpiForMonitor(nint hmonitor, int dpiType, out uint dpiX, out uint dpiY);
}
