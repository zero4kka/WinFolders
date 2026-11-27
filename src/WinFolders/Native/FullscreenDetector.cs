using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace WinFolders.Native;

/// <summary>
/// Detects fullscreen games, borderless-fullscreen apps, fullscreen videos, lock screens,
/// AND maximized applications completely occluding the desktop folder so Liquid Glass
/// automatically pauses with 0% CPU impact whenever the folder isn't visible.
/// </summary>
public static class FullscreenDetector
{
    private enum QUERY_USER_NOTIFICATION_STATE
    {
        QUNS_NOT_PRESENT = 1,
        QUNS_BUSY = 2,
        QUNS_RUNNING_D3D_FULL_SCREEN = 3,
        QUNS_PRESENTATION_MODE = 4,
        QUNS_ACCEPTS_NOTIFICATIONS = 5,
        QUNS_QUIET_TIME = 6,
        QUNS_APP = 7
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private static readonly uint CurrentProcessId = (uint)Environment.ProcessId;

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE pquns);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    /// <summary>
    /// Returns true if a fullscreen app, lock screen, or maximized/occluding foreground window
    /// covers the given desktop folder window.
    /// </summary>
    public static bool IsFullscreenActiveForWindow(Window folderWindow)
    {
        try
        {
            // 1. Global Windows state (Exclusive D3D/Vulkan, Lock Screen, Presentation Mode)
            if (SHQueryUserNotificationState(out var state) == 0)
            {
                if (state is QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN
                    or QUERY_USER_NOTIFICATION_STATE.QUNS_NOT_PRESENT
                    or QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE)
                {
                    return true;
                }
            }

            // 2. Active foreground window check on the same monitor
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || !IsWindowVisible(fg) || IsIconic(fg))
                return false;

            GetWindowThreadProcessId(fg, out uint fgPid);
            if (fgPid == CurrentProcessId)
                return false;

            var cls = new StringBuilder(64);
            GetClassName(fg, cls, cls.Capacity);
            string className = cls.ToString();
            if (className is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow")
                return false;

            IntPtr fgMonitor = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
            var folderHwnd = new WindowInteropHelper(folderWindow).Handle;
            if (folderHwnd != IntPtr.Zero)
            {
                IntPtr folderMonitor = MonitorFromWindow(folderHwnd, MONITOR_DEFAULTTONEAREST);
                if (fgMonitor != folderMonitor)
                    return false;
            }

            if (!GetWindowRect(fg, out RECT winRect))
                return false;

            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(fgMonitor, ref mi))
                return false;

            // Maximized window on the same monitor completely covers the desktop layer
            if (IsZoomed(fg))
                return true;

            // Borderless fullscreen or F11 covering entire monitor
            const int tol = 2;
            bool coversMonitor =
                winRect.Left <= mi.rcMonitor.Left + tol &&
                winRect.Top <= mi.rcMonitor.Top + tol &&
                winRect.Right >= mi.rcMonitor.Right - tol &&
                winRect.Bottom >= mi.rcMonitor.Bottom - tol;

            if (coversMonitor)
                return true;

            // Pause if a floating foreground window covers >= 50% of this folder's area (avoids refracting other apps)
            if (folderHwnd != IntPtr.Zero && GetWindowRect(folderHwnd, out RECT folderRect))
            {
                int interLeft = Math.Max(winRect.Left, folderRect.Left);
                int interTop = Math.Max(winRect.Top, folderRect.Top);
                int interRight = Math.Min(winRect.Right, folderRect.Right);
                int interBottom = Math.Min(winRect.Bottom, folderRect.Bottom);

                if (interRight > interLeft && interBottom > interTop)
                {
                    long interArea = (long)(interRight - interLeft) * (interBottom - interTop);
                    long folderArea = Math.Max(1L, (long)(folderRect.Right - folderRect.Left) * (folderRect.Bottom - folderRect.Top));
                    if (interArea * 2 >= folderArea)
                        return true;
                }
            }

            return false;
        }
        catch
        {
            return false;
        }
    }
}
