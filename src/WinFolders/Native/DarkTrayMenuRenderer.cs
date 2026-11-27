using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WinFolders.Native;

/// <summary>
/// Sleek dark minimalist renderer for the WinForms system tray ContextMenuStrip,
/// matching WinFolders' rounded dark glass aesthetic.
/// </summary>
public sealed class DarkTrayMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkTrayMenuRenderer() : base(new DarkColorTable())
    {
        RoundedEdges = true;
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        using var bg = new SolidBrush(Color.FromArgb(255, 20, 22, 30));
        e.Graphics.FillRectangle(bg, e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var pen = new Pen(Color.FromArgb(65, 255, 255, 255), 1f);
        var r = new Rectangle(0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        e.Graphics.DrawRectangle(pen, r);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(4, 1, e.Item.Width - 8, e.Item.Height - 2);

        if (e.Item.Selected && e.Item.Enabled)
        {
            using var hoverBrush = new SolidBrush(Color.FromArgb(46, 255, 255, 255));
            using var path = RoundedRect(rect, 6);
            e.Graphics.FillPath(hoverBrush, path);
        }
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled
            ? Color.FromArgb(241, 245, 249)
            : Color.FromArgb(120, 148, 163, 184);
        base.OnRenderItemText(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var r = e.ImageRectangle;
        using var pen = new Pen(Color.FromArgb(255, 59, 130, 246), 1.8f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        float x = r.X + 3;
        float y = r.Y + 4;
        e.Graphics.DrawLines(pen,
        [
            new PointF(x, y + 4.5f),
            new PointF(x + 3.2f, y + 7.6f),
            new PointF(x + 9.2f, y + 1.2f)
        ]);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        int y = e.Item.Height / 2;
        using var pen = new Pen(Color.FromArgb(32, 255, 255, 255), 1f);
        e.Graphics.DrawLine(pen, 10, y, e.Item.Width - 10, y);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = Color.FromArgb(180, 203, 213, 225);
        base.OnRenderArrow(e);
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private sealed class DarkColorTable : ProfessionalColorTable
    {
        public override Color MenuBorder => Color.FromArgb(65, 255, 255, 255);
        public override Color ToolStripDropDownBackground => Color.FromArgb(255, 20, 22, 30);
        public override Color ImageMarginGradientBegin => Color.FromArgb(255, 20, 22, 30);
        public override Color ImageMarginGradientMiddle => Color.FromArgb(255, 20, 22, 30);
        public override Color ImageMarginGradientEnd => Color.FromArgb(255, 20, 22, 30);
        public override Color MenuItemSelected => Color.FromArgb(46, 255, 255, 255);
        public override Color MenuItemBorder => Color.Transparent;
    }
}
