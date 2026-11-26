using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

namespace WinFolders.Native;

public readonly record struct DesktopGridMetrics(
    double OriginLeft,
    double OriginTop,
    double WorkRight,
    double WorkBottom,
    double CellWidth,
    double CellHeight);

/// <summary>
/// Reads the live Windows Explorer desktop icon grid (SysListView32 LVM_GETITEMSPACING)
/// and aligns widget positions and dimensions cleanly to it.
/// </summary>
public static class DesktopGridHelper
{
    private const int LVM_GETITEMSPACING = 0x1033;
    private const double CellInsetDip = 8.0;

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    /// <summary>
    /// Queries the exact Windows desktop icon grid spacing (in DIPs) for the monitor containing the point.
    /// </summary>
    public static DesktopGridMetrics GetMetricsForPoint(double xDip, double yDip, DpiScale dpi)
    {
        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(
            (int)Math.Round(xDip * dpi.DpiScaleX),
            (int)Math.Round(yDip * dpi.DpiScaleY)));

        double workLeft = screen.WorkingArea.Left / dpi.DpiScaleX;
        double workTop = screen.WorkingArea.Top / dpi.DpiScaleY;
        double workRight = screen.WorkingArea.Right / dpi.DpiScaleX;
        double workBottom = screen.WorkingArea.Bottom / dpi.DpiScaleY;

        double cellW = SystemParameters.IconGridWidth;
        double cellH = SystemParameters.IconGridHeight;

        try
        {
            IntPtr desktopHost = DesktopWindowHelper.FindDesktopShellHost();
            if (desktopHost != IntPtr.Zero)
            {
                IntPtr defView = FindWindowEx(desktopHost, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (defView != IntPtr.Zero)
                {
                    IntPtr listView = FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
                    if (listView != IntPtr.Zero)
                    {
                        int packed = unchecked((int)SendMessage(listView, LVM_GETITEMSPACING, IntPtr.Zero, IntPtr.Zero).ToInt64());
                        int cxPx = packed & 0xFFFF;
                        int cyPx = (packed >> 16) & 0xFFFF;

                        if (cxPx >= 40 && cxPx <= 300 && cyPx >= 40 && cyPx <= 300)
                        {
                            cellW = cxPx / dpi.DpiScaleX;
                            cellH = cyPx / dpi.DpiScaleY;
                        }
                    }
                }
            }
        }
        catch
        {
            // Keep SystemParameters fallback
        }

        // Guard against unusual values
        cellW = Math.Clamp(cellW, 56, 200);
        cellH = Math.Clamp(cellH, 64, 200);

        // Windows desktop icons start with a subtle top-left margin inside the work area
        return new DesktopGridMetrics(
            OriginLeft: workLeft + 2,
            OriginTop: workTop + 2,
            WorkRight: workRight,
            WorkBottom: workBottom,
            CellWidth: cellW,
            CellHeight: cellH);
    }

    /// <summary>
    /// Aligns the widget outer size to an exact integer span of Windows desktop grid cells.
    /// </summary>
    public static (double Width, double Height) AlignSizeToGrid(
        double desiredWidth,
        double desiredHeight,
        DesktopGridMetrics metrics)
    {
        int spanCols = Math.Max(2, (int)Math.Round(desiredWidth / metrics.CellWidth));
        int spanRows = Math.Max(2, (int)Math.Round(desiredHeight / metrics.CellHeight));

        double w = Math.Max(110, spanCols * metrics.CellWidth - CellInsetDip);
        double h = Math.Max(110, spanRows * metrics.CellHeight - CellInsetDip);
        return (Math.Round(w), Math.Round(h));
    }

    /// <summary>
    /// Snaps the widget's top-left corner to the nearest Windows desktop grid cell,
    /// keeping the entire widget within the monitor working area.
    /// </summary>
    public static (double Left, double Top) SnapPositionToGrid(
        double left,
        double top,
        double width,
        double height,
        DesktopGridMetrics metrics)
    {
        double halfInset = CellInsetDip / 2.0;

        int col = (int)Math.Round((left - metrics.OriginLeft - halfInset) / metrics.CellWidth);
        int row = (int)Math.Round((top - metrics.OriginTop - halfInset) / metrics.CellHeight);

        int maxCol = Math.Max(0, (int)Math.Floor((metrics.WorkRight - metrics.OriginLeft - width) / metrics.CellWidth));
        int maxRow = Math.Max(0, (int)Math.Floor((metrics.WorkBottom - metrics.OriginTop - height) / metrics.CellHeight));

        col = Math.Clamp(col, 0, maxCol);
        row = Math.Clamp(row, 0, maxRow);

        double snappedLeft = Math.Round(metrics.OriginLeft + col * metrics.CellWidth + halfInset);
        double snappedTop = Math.Round(metrics.OriginTop + row * metrics.CellHeight + halfInset);
        return (snappedLeft, snappedTop);
    }
}
