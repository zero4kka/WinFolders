using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace WinFolders.Native;

public static class Win32BlurHelper
{
    private enum AccentState
    {
        ACCENT_DISABLED = 0,
        ACCENT_ENABLE_GRADIENT = 1,
        ACCENT_ENABLE_TRANSPARENTGRADIENT = 2,
        ACCENT_ENABLE_BLURBEHIND = 3,
        ACCENT_ENABLE_ACRYLICBLURBEHIND = 4,
        ACCENT_INVALID_STATE = 5
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public AccentState AccentState;
        public uint AccentFlags;
        public uint GradientColor;
        public uint AnimationId;
    }

    private enum WindowCompositionAttribute
    {
        WCA_ACCENT_POLICY = 19
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public WindowCompositionAttribute Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int nLeftRect, int nTopRect, int nRightRect, int nBottomRect, int nWidthEllipse, int nHeightEllipse);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    /// <summary>
    /// Enables dark mode title bar on Windows 10/11 for standard chrome windows (e.g. Settings).
    /// </summary>
    public static void EnableDarkTitleBar(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        int useDark = 1;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));
    }

    /// <summary>
    /// Applies or disables Windows Acrylic blur behind a transparent WPF window,
    /// clipping the blur region to match the rounded corner radius.
    /// </summary>
    public static void ApplyAcrylic(Window window, bool enableBlur, double cornerRadiusDip)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        if (!enableBlur)
        {
            SetAccent(hwnd, AccentState.ACCENT_DISABLED, 0);
            // Reset window region so WPF's smooth anti-aliased transparency renders freely.
            SetWindowRgn(hwnd, IntPtr.Zero, true);
            return;
        }

        // Use a minimal alpha tint (0x01) in DWM so DWM renders pure frosted blur,
        // while WPF's Border brush paints the exact user-chosen color & opacity smoothly.
        uint minimalTint = 0x01000000;
        SetAccent(hwnd, AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND, minimalTint);
        ApplyRoundedRegion(window, hwnd, cornerRadiusDip);
    }

    public static void UpdateRoundedRegion(Window window, bool blurEnabled, double cornerRadiusDip)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        if (!blurEnabled)
        {
            SetWindowRgn(hwnd, IntPtr.Zero, true);
            return;
        }

        ApplyRoundedRegion(window, hwnd, cornerRadiusDip);
    }

    private static void ApplyRoundedRegion(Window window, IntPtr hwnd, double cornerRadiusDip)
    {
        if (window.ActualWidth <= 0 || window.ActualHeight <= 0) return;

        var dpi = VisualTreeHelper.GetDpi(window);
        int widthPx = (int)Math.Round(window.ActualWidth * dpi.DpiScaleX);
        int heightPx = (int)Math.Round(window.ActualHeight * dpi.DpiScaleY);
        int radiusPx = (int)Math.Round(cornerRadiusDip * dpi.DpiScaleX);

        // +1 ensures right/bottom borders are not clipped off by GDI exclusive bounds.
        IntPtr rgn = CreateRoundRectRgn(0, 0, widthPx + 1, heightPx + 1, radiusPx * 2, radiusPx * 2);
        if (rgn != IntPtr.Zero)
        {
            int res = SetWindowRgn(hwnd, rgn, true);
            if (res == 0)
            {
                // OS only takes ownership on success.
                DeleteObject(rgn);
            }
        }
    }

    private static void SetAccent(IntPtr hwnd, AccentState state, uint gradientColor)
    {
        var accent = new AccentPolicy
        {
            AccentState = state,
            AccentFlags = state == AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND ? 2u : 0u,
            GradientColor = gradientColor,
            AnimationId = 0
        };

        int size = Marshal.SizeOf(accent);
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, ptr, false);
            var data = new WindowCompositionAttributeData
            {
                Attribute = WindowCompositionAttribute.WCA_ACCENT_POLICY,
                SizeOfData = size,
                Data = ptr
            };
            SetWindowCompositionAttribute(hwnd, ref data);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }
}
