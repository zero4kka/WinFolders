using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Brushes = System.Windows.Media.Brushes;

namespace WinFolders.Native;

public readonly record struct BuiltInIconDescriptor(string Id, string LabelRu, string LabelEn);

/// <summary>
/// Built-in crisp minimalist vector icons (rendered at any resolution via WPF Geometry)
/// plus a smart monochrome converter so regular app icons can match minimalist dark/light docks.
/// </summary>
public static class BuiltInIcons
{
    public const string Prefix = "builtin:";

    public static readonly IReadOnlyList<BuiltInIconDescriptor> All =
    [
        new("openai", "ChatGPT / OpenAI", "ChatGPT / OpenAI"),
        new("gemini", "Gemini", "Gemini"),
        new("claude", "Claude", "Claude"),
        new("grok", "Grok", "Grok"),
        new("perplexity", "Perplexity", "Perplexity"),
        new("globe", "Браузер", "Browser"),
        new("terminal", "Терминал", "Terminal"),
        new("code", "Код", "Code"),
        new("music", "Музыка", "Music"),
        new("mail", "Почта", "Mail"),
        new("gamepad", "Игры", "Games"),
        new("folder", "Папка", "Folder"),
        new("bolt", "Быстрое действие", "Quick Action")
    ];

    public static bool IsBuiltIn(string? iconPath) =>
        !string.IsNullOrWhiteSpace(iconPath) &&
        iconPath.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    public static string GetId(string iconPath) =>
        IsBuiltIn(iconPath) ? iconPath[Prefix.Length..].Trim().ToLowerInvariant() : string.Empty;

    public static string MakePath(string id) => $"{Prefix}{id.Trim().ToLowerInvariant()}";

    public static ImageSource? Render(string id, int sizePx, Color color)
    {
        id = id.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(id)) return null;

        int px = Math.Clamp(sizePx, 24, 256);
        var brush = new SolidColorBrush(color);
        brush.Freeze();

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            double scale = px / 24.0;
            dc.PushTransform(new ScaleTransform(scale, scale));
            DrawGlyph(dc, id, brush);
            dc.Pop();
        }

        var rtb = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        return rtb;
    }

    private static Pen MakePen(System.Windows.Media.Brush brush, double thickness = 1.65)
    {
        var pen = new Pen(brush, thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        pen.Freeze();
        return pen;
    }

    private static void DrawGlyph(DrawingContext dc, string id, System.Windows.Media.Brush brush)
    {
        switch (id)
        {
            case "openai":
                DrawOpenAiKnot(dc, brush);
                break;

            case "gemini":
            {
                var g = Geometry.Parse("M 12,2.5 C 12.7,8.4 15.6,11.3 21.5,12 C 15.6,12.7 12.7,15.6 12,21.5 C 11.3,15.6 8.4,12.7 2.5,12 C 8.4,11.3 11.3,8.4 12,2.5 Z");
                dc.DrawGeometry(brush, null, g);
                break;
            }

            case "claude":
                DrawClaudeStarburst(dc, brush);
                break;

            case "grok":
                DrawGrokGlyph(dc, brush);
                break;

            case "perplexity":
                DrawPerplexityGlyph(dc, brush);
                break;

            case "globe":
            {
                var p = MakePen(brush, 1.55);
                dc.DrawEllipse(null, p, new Point(12, 12), 8.5, 8.5);
                dc.DrawEllipse(null, p, new Point(12, 12), 3.8, 8.5);
                dc.DrawLine(p, new Point(3.8, 9.2), new Point(20.2, 9.2));
                dc.DrawLine(p, new Point(3.8, 14.8), new Point(20.2, 14.8));
                break;
            }

            case "terminal":
            {
                var p = MakePen(brush, 1.85);
                dc.DrawGeometry(null, p, Geometry.Parse("M 5,7 L 10.5,12 L 5,17"));
                dc.DrawLine(p, new Point(12.2, 17), new Point(19.2, 17));
                break;
            }

            case "code":
            {
                var p = MakePen(brush, 1.75);
                dc.DrawGeometry(null, p, Geometry.Parse("M 8.5,7.2 L 3.8,12 L 8.5,16.8"));
                dc.DrawGeometry(null, p, Geometry.Parse("M 15.5,7.2 L 20.2,12 L 15.5,16.8"));
                dc.DrawLine(p, new Point(13.4, 5.8), new Point(10.6, 18.2));
                break;
            }

            case "music":
            {
                var p = MakePen(brush, 1.7);
                dc.DrawGeometry(null, p, Geometry.Parse("M 9.2,17.2 L 9.2,6.4 L 18.6,4.8 L 18.6,15.6"));
                dc.DrawEllipse(brush, null, new Point(7.2, 17.6), 2.5, 2.0);
                dc.DrawEllipse(brush, null, new Point(16.6, 16.0), 2.5, 2.0);
                break;
            }

            case "mail":
            {
                var p = MakePen(brush, 1.6);
                dc.DrawRoundedRectangle(null, p, new Rect(3.2, 5.8, 17.6, 12.4), 2.4, 2.4);
                dc.DrawGeometry(null, p, Geometry.Parse("M 4.2,7.2 L 12,13.1 L 19.8,7.2"));
                break;
            }

            case "gamepad":
            {
                var p = MakePen(brush, 1.55);
                dc.DrawGeometry(null, p, Geometry.Parse(
                    "M 6.8,8.5 L 17.2,8.5 C 19.5,8.5 21,10.6 21,13.2 C 21,15.8 19.8,17.8 18.1,17.8 C 16.9,17.8 16.1,16.7 15.1,15.8 L 8.9,15.8 C 7.9,16.7 7.1,17.8 5.9,17.8 C 4.2,17.8 3,15.8 3,13.2 C 3,10.6 4.5,8.5 6.8,8.5 Z"));
                dc.DrawLine(p, new Point(6.6, 12.2), new Point(9.4, 12.2));
                dc.DrawLine(p, new Point(8.0, 10.8), new Point(8.0, 13.6));
                dc.DrawEllipse(brush, null, new Point(15.2, 11.4), 0.9, 0.9);
                dc.DrawEllipse(brush, null, new Point(17.1, 13.1), 0.9, 0.9);
                break;
            }

            case "folder":
            {
                var p = MakePen(brush, 1.6);
                dc.DrawGeometry(null, p, Geometry.Parse(
                    "M 3.2,7.2 C 3.2,6.0 4.2,5.0 5.4,5.0 L 9.5,5.0 L 11.4,7.4 L 18.6,7.4 C 19.8,7.4 20.8,8.4 20.8,9.6 L 20.8,17.0 C 20.8,18.2 19.8,19.2 18.6,19.2 L 5.4,19.2 C 4.2,19.2 3.2,18.2 3.2,17.0 Z"));
                break;
            }

            case "bolt":
            {
                var g = Geometry.Parse("M 13.4,2.5 L 5.2,13.2 L 11.4,13.2 L 10.4,21.5 L 18.8,10.6 L 12.6,10.6 Z");
                dc.DrawGeometry(brush, null, g);
                break;
            }

            default:
            {
                var p = MakePen(brush, 1.6);
                dc.DrawEllipse(null, p, new Point(12, 12), 7.5, 7.5);
                break;
            }
        }
    }

    private static void DrawOpenAiKnot(DrawingContext dc, System.Windows.Media.Brush brush)
    {
        // Classic 6-lobed interlocking hexagonal blossom knot with tight center weave
        var pen = MakePen(brush, 1.48);
        for (int i = 0; i < 6; i++)
        {
            double angle = i * 60.0 - 90.0;
            dc.PushTransform(new RotateTransform(angle, 12, 12));

            var seg = Geometry.Parse("M 9.9,8.75 L 13.3,6.55 C 15.65,5.05 18.4,6.75 18.4,9.5 L 18.4,13.15");
            dc.DrawGeometry(null, pen, seg);

            dc.Pop();
        }
    }

    private static void DrawClaudeStarburst(DrawingContext dc, System.Windows.Media.Brush brush)
    {
        // Organic 12-ray rounded starburst inspired by Claude's minimalist mark
        (double AngleDeg, double Length, double HalfWidth)[] rays =
        [
            (0,   8.8, 1.12),
            (28,  7.4, 0.92),
            (58,  8.6, 1.08),
            (89,  6.8, 0.90),
            (118, 8.9, 1.12),
            (149, 7.5, 0.94),
            (179, 8.6, 1.10),
            (208, 7.2, 0.92),
            (239, 8.9, 1.10),
            (269, 7.0, 0.90),
            (300, 8.7, 1.10),
            (330, 7.6, 0.94)
        ];

        foreach (var (angle, len, hw) in rays)
        {
            dc.PushTransform(new RotateTransform(angle, 12, 12));
            var sg = new StreamGeometry();
            using (var ctx = sg.Open())
            {
                ctx.BeginFigure(new Point(12 - hw * 0.65, 12), isFilled: true, isClosed: true);
                ctx.LineTo(new Point(12 - hw, 12 - len + hw), isStroked: false, isSmoothJoin: false);
                ctx.ArcTo(new Point(12 + hw, 12 - len + hw), new System.Windows.Size(hw, hw), 0, false, SweepDirection.Clockwise, false, false);
                ctx.LineTo(new Point(12 + hw * 0.65, 12), isStroked: false, isSmoothJoin: false);
            }
            sg.Freeze();
            dc.DrawGeometry(brush, null, sg);
            dc.Pop();
        }

        dc.DrawEllipse(brush, null, new Point(12, 12), 2.55, 2.55);
    }

    private static void DrawGrokGlyph(DrawingContext dc, System.Windows.Media.Brush brush)
    {
        // Minimalist broken ring with gaps aligned exactly to the 45-degree diagonal slash
        var ringPen = MakePen(brush, 2.25);
        dc.DrawArcCompat(ringPen, new Point(12, 12), 6.2, -26, 116);
        dc.DrawArcCompat(ringPen, new Point(12, 12), 6.2, 154, 296);

        var slash = Geometry.Parse("M 4.0,20.0 L 10.7,11.9 L 20.0,4.0 L 13.3,12.1 Z");
        dc.DrawGeometry(brush, null, slash);
    }

    private static void DrawPerplexityGlyph(DrawingContext dc, System.Windows.Media.Brush brush)
    {
        // Crisp Perplexity-style geometric folded prism / wireframe mark
        var p = MakePen(brush, 1.30);

        // Center vertical spine
        dc.DrawLine(p, new Point(12, 3.2), new Point(12, 20.8));

        // Upper peaks meeting center
        dc.DrawGeometry(null, p, Geometry.Parse("M 12,10.2 L 6.8,4.0 L 6.8,9.0"));
        dc.DrawGeometry(null, p, Geometry.Parse("M 12,10.2 L 17.2,4.0 L 17.2,9.0"));

        // Outer side box wings (left and right open shoulders meeting the center spine cleanly)
        dc.DrawGeometry(null, p, Geometry.Parse("M 12,10.2 L 5.0,10.2 L 5.0,15.2 L 6.8,15.2"));
        dc.DrawGeometry(null, p, Geometry.Parse("M 12,10.2 L 19.0,10.2 L 19.0,15.2 L 17.2,15.2"));

        // Lower folded ribbons meeting the bottom spine
        dc.DrawGeometry(null, p, Geometry.Parse("M 12,10.2 L 6.8,15.2 L 6.8,20.2 L 12,14.8"));
        dc.DrawGeometry(null, p, Geometry.Parse("M 12,10.2 L 17.2,15.2 L 17.2,20.2 L 12,14.8"));
    }

    /// <summary>
    /// Converts any bitmap icon to a clean monochrome icon:
    /// - Transparent-background icons (glyphs, PNG logos, unplated Store icons) become crisp flat tint silhouettes.
    /// - Opaque square icons gracefully convert to high-contrast grayscale so they never turn into solid boxes.
    /// </summary>
    public static ImageSource ToMonochrome(ImageSource source, Color tintColor)
    {
        try
        {
            if (source is not BitmapSource bmpSrc)
                return source;

            var formatted = new FormatConvertedBitmap(bmpSrc, PixelFormats.Bgra32, null, 0);
            int w = formatted.PixelWidth;
            int h = formatted.PixelHeight;
            if (w <= 0 || h <= 0) return source;

            int stride = w * 4;
            byte[] pixels = new byte[stride * h];
            formatted.CopyPixels(pixels, stride, 0);

            int total = w * h;
            int transparentCount = 0;
            for (int i = 3; i < pixels.Length; i += 4)
            {
                if (pixels[i] < 40) transparentCount++;
            }

            bool hasAlphaCutout = transparentCount >= total * 0.10;
            bool isLightTint = (0.299 * tintColor.R + 0.587 * tintColor.G + 0.114 * tintColor.B) > 128;

            for (int i = 0; i < pixels.Length; i += 4)
            {
                byte b = pixels[i];
                byte g = pixels[i + 1];
                byte r = pixels[i + 2];
                byte a = pixels[i + 3];
                if (a == 0) continue;

                if (hasAlphaCutout)
                {
                    // Flat crisp silhouette preserving smooth anti-aliased alpha edges
                    pixels[i] = tintColor.B;
                    pixels[i + 1] = tintColor.G;
                    pixels[i + 2] = tintColor.R;
                    pixels[i + 3] = a;
                }
                else
                {
                    // Opaque icon fallback: crisp balanced grayscale
                    double lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
                    double adjusted = isLightTint
                        ? Math.Clamp(0.28 + lum * 0.72, 0.0, 1.0)
                        : Math.Clamp(lum * 0.85, 0.0, 1.0);
                    byte v = (byte)Math.Round(adjusted * 255);
                    pixels[i] = v;
                    pixels[i + 1] = v;
                    pixels[i + 2] = v;
                }
            }

            var result = BitmapSource.Create(w, h, bmpSrc.DpiX, bmpSrc.DpiY, PixelFormats.Bgra32, null, pixels, stride);
            result.Freeze();
            return result;
        }
        catch
        {
            return source;
        }
    }

    private static void DrawArcCompat(this DrawingContext dc, Pen pen, Point center, double radius, double startDeg, double endDeg)
    {
        double startRad = startDeg * Math.PI / 180.0;
        double endRad = endDeg * Math.PI / 180.0;

        var startPt = new Point(center.X + Math.Cos(startRad) * radius, center.Y + Math.Sin(startRad) * radius);
        var endPt = new Point(center.X + Math.Cos(endRad) * radius, center.Y + Math.Sin(endRad) * radius);
        bool isLargeArc = Math.Abs(endDeg - startDeg) > 180.0;

        var fig = new PathFigure { StartPoint = startPt, IsFilled = false, IsClosed = false };
        fig.Segments.Add(new ArcSegment(endPt, new System.Windows.Size(radius, radius), 0, isLargeArc, SweepDirection.Clockwise, true));
        var geom = new PathGeometry([fig]);
        geom.Freeze();
        dc.DrawGeometry(null, pen, geom);
    }
}
