using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace WinFolders.Native;

/// <summary>
/// Pins folder widget windows to the Windows desktop layer:
/// - Hidden from Alt+Tab and taskbar (WS_EX_TOOLWINDOW)
/// - Survives Win+D ("Show Desktop") via Progman/WorkerW owner
/// - Automatically re-attaches if explorer.exe restarts (TaskbarCreated message)
/// - Clamps off-screen folders back onto visible monitors after display changes
/// </summary>
public static class DesktopWindowHelper
{
    private const int GWL_EXSTYLE = -20;
    private const int GWLP_HWNDPARENT = -8;
    private const long WS_EX_TOOLWINDOW = 0x00000080L;
    private const long WS_EX_APPWINDOW = 0x00040000L;
    private const long WS_EX_TRANSPARENT = 0x00000020L;
    private const long WS_EX_NOACTIVATE = 0x08000000L;

    private const int WM_WINDOWPOSCHANGING = 0x0046;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private static readonly IntPtr HWND_NOTOPMOST = new(-2);
    private static readonly IntPtr HWND_BOTTOM = new(1);
    private static readonly int WM_TASKBARCREATED = RegisterWindowMessage("TaskbarCreated");
    private static readonly HashSet<IntPtr> OverlayElevatedWindows = [];

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPOS
    {
        public IntPtr hwnd;
        public IntPtr hwndInsertAfter;
        public int x;
        public int y;
        public int cx;
        public int cy;
        public uint flags;
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern int RegisterWindowMessage(string lpString);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    private static IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex) =>
        IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex) : new IntPtr(GetWindowLong32(hWnd, nIndex));

    private static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong) =>
        IntPtr.Size == 8 ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong) : new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));

    public static IntPtr FindDesktopShellHost()
    {
        IntPtr progman = FindWindow("Progman", null);
        if (progman != IntPtr.Zero && FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
        {
            return progman;
        }

        IntPtr workerHost = IntPtr.Zero;
        EnumWindows((topHandle, _) =>
        {
            IntPtr defView = FindWindowEx(topHandle, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (defView != IntPtr.Zero)
            {
                workerHost = topHandle;
                return false;
            }
            return true;
        }, IntPtr.Zero);

        return workerHost != IntPtr.Zero ? workerHost : progman;
    }

    public static void AttachToDesktopLayer(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        exStyle = (exStyle | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW;
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));

        ReattachOwnerAndBottom(hwnd);

        var source = HwndSource.FromHwnd(hwnd);
        source?.AddHook(DesktopLayerWndProc);
    }

    private static void ReattachOwnerAndBottom(IntPtr hwnd)
    {
        IntPtr desktopHost = FindDesktopShellHost();
        if (desktopHost != IntPtr.Zero)
        {
            SetWindowLongPtr(hwnd, GWLP_HWNDPARENT, desktopHost);
        }

        const uint SWP_NOSIZE = 0x0001;
        const uint SWP_NOMOVE = 0x0002;
        SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
    }

    public static void HideFromAltTab(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        exStyle = (exStyle | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW;
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));
    }

    public static void MakeClickThroughOverlay(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        exStyle = (exStyle | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE) & ~WS_EX_APPWINDOW;
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));
    }

    /// <summary>
    /// Clamps a window back into the nearest visible monitor's working area
    /// (prevents folders from disappearing after monitor disconnect or resolution change).
    /// </summary>
    public static bool EnsureInsideVisibleScreen(Window window)
    {
        if (!window.IsLoaded) return false;

        var dpi = VisualTreeHelper.GetDpi(window);
        double w = window.ActualWidth > 0 ? window.ActualWidth : window.Width;
        double h = window.ActualHeight > 0 ? window.ActualHeight : window.Height;
        int cx = (int)Math.Round((window.Left + w / 2.0) * dpi.DpiScaleX);
        int cy = (int)Math.Round((window.Top + h / 2.0) * dpi.DpiScaleY);

        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(cx, cy));
        double workLeft = screen.WorkingArea.Left / dpi.DpiScaleX;
        double workTop = screen.WorkingArea.Top / dpi.DpiScaleY;
        double workRight = screen.WorkingArea.Right / dpi.DpiScaleX;
        double workBottom = screen.WorkingArea.Bottom / dpi.DpiScaleY;

        double clampedLeft = Math.Clamp(window.Left, workLeft + 4, Math.Max(workLeft + 4, workRight - w - 4));
        double clampedTop = Math.Clamp(window.Top, workTop + 4, Math.Max(workTop + 4, workBottom - h - 4));

        if (Math.Abs(clampedLeft - window.Left) > 1.0 || Math.Abs(clampedTop - window.Top) > 1.0)
        {
            window.Left = Math.Round(clampedLeft);
            window.Top = Math.Round(clampedTop);
            return true;
        }
        return false;
    }

    public static void SetOverlayElevated(Window window, bool elevated)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        const uint SWP_NOSIZE = 0x0001;
        const uint SWP_NOMOVE = 0x0002;

        if (elevated)
        {
            OverlayElevatedWindows.Add(hwnd);
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
        }
        else
        {
            // Keep hwnd inside OverlayElevatedWindows WHILE calling SetWindowPos so
            // DesktopLayerWndProc does not inject SWP_NOZORDER and block lowering back to desktop!
            try
            {
                SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
                SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
            }
            finally
            {
                OverlayElevatedWindows.Remove(hwnd);
            }
        }
    }

    private static IntPtr DesktopLayerWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_TASKBARCREATED && WM_TASKBARCREATED != 0)
        {
            if (!OverlayElevatedWindows.Contains(hwnd))
            {
                ReattachOwnerAndBottom(hwnd);
            }
            return IntPtr.Zero;
        }

        if (msg == WM_WINDOWPOSCHANGING && lParam != IntPtr.Zero && !OverlayElevatedWindows.Contains(hwnd))
        {
            var pos = Marshal.PtrToStructure<WINDOWPOS>(lParam);
            pos.flags |= SWP_NOZORDER;
            Marshal.StructureToPtr(pos, lParam, false);
        }

        return IntPtr.Zero;
    }
}
