using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinFolders.Native;

/// <summary>
/// Zero-allocation reusable screen region capturer using a single persistent GDI DIBSection
/// and WPF WriteableBitmap, designed for smooth 25 FPS Liquid Glass backdrop refraction.
/// </summary>
public sealed class LiveBackdropCapturer : IDisposable
{
    private const uint SRCCOPY = 0x00CC0020;
    private const uint BI_RGB = 0;
    private const uint DIB_RGB_COLORS = 0;
    private const uint WDA_NONE = 0x00000000;
    private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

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
    /// Returns true if a valid frame was copied; never throws on locked/headless desktops.
    /// </summary>
    public unsafe bool CaptureBehindWindow(Window window)
    {
        if (_disposed || !window.IsVisible || window.ActualWidth <= 0 || window.ActualHeight <= 0)
            return false;

        var dpi = VisualTreeHelper.GetDpi(window);
        int srcX = (int)Math.Round(window.Left * dpi.DpiScaleX);
        int srcY = (int)Math.Round(window.Top * dpi.DpiScaleY);
        int wPx = Math.Max(1, (int)Math.Round(window.ActualWidth * dpi.DpiScaleX));
        int hPx = Math.Max(1, (int)Math.Round(window.ActualHeight * dpi.DpiScaleY));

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

        _targetBitmap.Lock();
        try
        {
            long bytes = (long)wPx * hPx * 4;
            Buffer.MemoryCopy((void*)_dibBits, (void*)_targetBitmap.BackBuffer, bytes, bytes);
            _targetBitmap.AddDirtyRect(new Int32Rect(0, 0, wPx, hPx));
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
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ReleaseGdiResources();
        _targetBitmap = null;
    }
}
