using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinFolders.Services;

/// <summary>
/// Captures the live screen region underneath an expanded folder popup right before it appears,
/// without holding a permanent 4K wallpaper bitmap in RAM.
/// </summary>
public static class DesktopBackdropService
{
    public const int BlurEdgeMarginDip = 32;

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);

    public static ImageSource? CaptureLiveBackdrop(double leftDip, double topDip, double widthDip, double heightDip, DpiScale dpi, int marginDip = BlurEdgeMarginDip)
    {
        try
        {
            int marginPx = (int)Math.Round(marginDip * dpi.DpiScaleX);
            int x = (int)Math.Round(leftDip * dpi.DpiScaleX) - marginPx;
            int y = (int)Math.Round(topDip * dpi.DpiScaleY) - marginPx;
            int w = Math.Max(1, (int)Math.Round(widthDip * dpi.DpiScaleX) + marginPx * 2);
            int h = Math.Max(1, (int)Math.Round(heightDip * dpi.DpiScaleY) + marginPx * 2);

            using var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(x, y, 0, 0, new System.Drawing.Size(w, h), CopyPixelOperation.SourceCopy);
            }

            IntPtr hBitmap = bmp.GetHbitmap();
            try
            {
                var src = Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap,
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            finally
            {
                DeleteObject(hBitmap);
            }
        }
        catch
        {
            return null;
        }
    }
}
