using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace WinFolders.Native;

/// <summary>
/// Detects fullscreen games, borderless-fullscreen apps, fullscreen videos, and lock screens
/// so Liquid Glass capture automatically pauses with 0% CPU impact.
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
    /// Returns true if a fullscreen application (exclusive D3D/Vulkan, borderless fullscreen,
    /// F11 browser/video, or lock screen) is currently active on the same monitor as the given window.
    /// </summary>
    public static bool IsFullscreenActiveForWindow(Window folderWindow)
    {
        try
        {
            // 1. Check global Windows notification state (catches Exclusive DirectX/Vulkan & Lock Screen)
            if (SHQueryUserNotificationState(out var state) == 0)
            {
                if (state is QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN
                    or QUERY_USER_NOTIFICATION_STATE.QUNS_NOT_PRESENT
                    or QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE)
                {
                    return true;
                }
            }

            // 2. Check borderless fullscreen / F11 / video fullscreen on the same monitor
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || !IsWindowVisible(fg) || IsIconic(fg))
                return false;

            // Ignore our own WinFolders windows
            GetWindowThreadProcessId(fg, out uint fgPid);
            if (fgPid == CurrentProcessId)
                return false;

            // Ignore Windows desktop & taskbar shell classes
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

            // Fullscreen if foreground window covers the entire monitor bounds (within 2px tolerance)
            const int tol = 2;
            bool coversMonitor =
                winRect.Left <= mi.rcMonitor.Left + tol &&
                winRect.Top <= mi.rcMonitor.Top + tol &&
                winRect.Right >= mi.rcMonitor.Right - tol &&
                winRect.Bottom >= mi.rcMonitor.Bottom - tol;

            return coversMonitor;
        }
        catch
        {
            return false;
        }
    }
}
