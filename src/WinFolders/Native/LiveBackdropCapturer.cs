using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinFolders.Native;

/// <summary>
/// Zero-allocation reusable screen region capturer using a single persistent GDI DIBSection
/// and WPF WriteableBitmap.
/// Uses exact Win32 GetWindowRect physical coordinates (zero DPI rounding drift or DragMove lag)
/// and SIMD byte comparison to skip WPF GPU re-uploads when pixels behind the window are unchanged.
/// </summary>
public sealed class LiveBackdropCapturer : IDisposable
{
    private const uint SRCCOPY = 0x00CC0020;
    private const uint BI_RGB = 0;
    private const uint DIB_RGB_COLORS = 0;
    private const uint WDA_NONE = 0x00000000;
    private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
        public uint bmiColors;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hObject);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(
        IntPtr hdc,
        ref BITMAPINFO pbmi,
        uint iUsage,
        out IntPtr ppvBits,
        IntPtr hSection,
        uint dwOffset);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BitBlt(
        IntPtr hdcDest,
        int nXDest,
        int nYDest,
        int nWidth,
        int nHeight,
        IntPtr hdcSrc,
        int nXSrc,
        int nYSrc,
        uint dwRop);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    private IntPtr _memDc;
    private IntPtr _dibBitmap;
    private IntPtr _oldBitmap;
    private IntPtr _dibBits;
    private int _widthPx;
    private int _heightPx;
    private WriteableBitmap? _targetBitmap;
    private bool _hasUploadedInitialFrame;
    private bool _disposed;

    public WriteableBitmap? Bitmap => _targetBitmap;

    public static void SetExcludeFromCapture(Window window, bool exclude)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        SetWindowDisplayAffinity(hwnd, exclude ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE);
    }

    /// <summary>
    /// Captures the live desktop pixels directly behind the given window into the reusable WriteableBitmap.
    /// Uses exact Win32 physical window coordinates (optionally inset by insetDip for windows with drop margins).
    /// Skips WPF WriteableBitmap dirty-rect upload when the captured frame is byte-identical to the previous frame.
    /// </summary>
    public unsafe bool CaptureBehindWindow(Window window, double insetDip = 0, bool forceUpload = false)
    {
        if (_disposed || !window.IsVisible || window.ActualWidth <= 0 || window.ActualHeight <= 0)
            return false;

        int srcX;
        int srcY;
        int wPx;
        int hPx;

        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd != IntPtr.Zero && GetWindowRect(hwnd, out RECT rect))
        {
            var dpi = VisualTreeHelper.GetDpi(window);
            int insetX = insetDip > 0 ? (int)Math.Round(insetDip * dpi.DpiScaleX) : 0;
            int insetY = insetDip > 0 ? (int)Math.Round(insetDip * dpi.DpiScaleY) : 0;

            srcX = rect.Left + insetX;
            srcY = rect.Top + insetY;
            wPx = Math.Max(1, (rect.Right - rect.Left) - insetX * 2);
            hPx = Math.Max(1, (rect.Bottom - rect.Top) - insetY * 2);
        }
        else
        {
            var dpi = VisualTreeHelper.GetDpi(window);
            srcX = (int)Math.Round((window.Left + insetDip) * dpi.DpiScaleX);
            srcY = (int)Math.Round((window.Top + insetDip) * dpi.DpiScaleY);
            wPx = Math.Max(1, (int)Math.Round((window.ActualWidth - insetDip * 2) * dpi.DpiScaleX));
            hPx = Math.Max(1, (int)Math.Round((window.ActualHeight - insetDip * 2) * dpi.DpiScaleY));
        }

        EnsureBuffers(wPx, hPx);
        if (_memDc == IntPtr.Zero || _dibBits == IntPtr.Zero || _targetBitmap == null)
            return false;

        IntPtr screenDc = GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero) return false;

        bool ok;
        try
        {
            ok = BitBlt(_memDc, 0, 0, wPx, hPx, screenDc, srcX, srcY, SRCCOPY);
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, screenDc);
        }

        if (!ok) return false;

        int byteCount = checked(wPx * hPx * 4);

        // Fast SIMD equality check against existing WPF backbuffer:
        // when the pixels behind the folder haven't changed, skip Lock/AddDirtyRect/Unlock completely
        // so WPF does zero GPU shader re-rendering while staying ready for 60-120 FPS motion.
        if (_hasUploadedInitialFrame && !forceUpload)
        {
            var srcSpan = new ReadOnlySpan<byte>((void*)_dibBits, byteCount);
            var dstSpan = new ReadOnlySpan<byte>((void*)_targetBitmap.BackBuffer, byteCount);
            if (srcSpan.SequenceEqual(dstSpan))
            {
                return true;
            }
        }

        _targetBitmap.Lock();
        try
        {
            Buffer.MemoryCopy((void*)_dibBits, (void*)_targetBitmap.BackBuffer, byteCount, byteCount);
            _targetBitmap.AddDirtyRect(new Int32Rect(0, 0, wPx, hPx));
            _hasUploadedInitialFrame = true;
        }
        finally
        {
            _targetBitmap.Unlock();
        }

        return true;
    }

    private void EnsureBuffers(int wPx, int hPx)
    {
        if (wPx == _widthPx && hPx == _heightPx && _targetBitmap != null && _memDc != IntPtr.Zero)
            return;

        ReleaseGdiResources();

        IntPtr screenDc = GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero) return;

        try
        {
            _memDc = CreateCompatibleDC(screenDc);
            if (_memDc == IntPtr.Zero) return;

            var bmi = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                    biWidth = wPx,
                    biHeight = -hPx, // top-down DIB matching WPF WriteableBitmap layout
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = BI_RGB
                }
            };

            _dibBitmap = CreateDIBSection(_memDc, ref bmi, DIB_RGB_COLORS, out _dibBits, IntPtr.Zero, 0);
            if (_dibBitmap == IntPtr.Zero || _dibBits == IntPtr.Zero)
            {
                ReleaseGdiResources();
                return;
            }

            _oldBitmap = SelectObject(_memDc, _dibBitmap);
            _widthPx = wPx;
            _heightPx = hPx;
            _targetBitmap = new WriteableBitmap(wPx, hPx, 96, 96, PixelFormats.Bgr32, null);
            _hasUploadedInitialFrame = false;
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private void ReleaseGdiResources()
    {
        if (_memDc != IntPtr.Zero)
        {
            if (_oldBitmap != IntPtr.Zero)
            {
                SelectObject(_memDc, _oldBitmap);
                _oldBitmap = IntPtr.Zero;
            }
            if (_dibBitmap != IntPtr.Zero)
            {
                DeleteObject(_dibBitmap);
                _dibBitmap = IntPtr.Zero;
            }
            DeleteDC(_memDc);
            _memDc = IntPtr.Zero;
        }
        _dibBits = IntPtr.Zero;
        _widthPx = 0;
        _heightPx = 0;
        _hasUploadedInitialFrame = false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ReleaseGdiResources();
        _targetBitmap = null;
    }
}
