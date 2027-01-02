using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace WinFolders.Native;

public readonly record struct BuiltInIconDescriptor(string Id, string LabelRu, string LabelEn);

/// <summary>
/// Built-in crisp vector icons following Google Material 3 / Material Symbols Rounded
/// (24x24 optical grid, 2px safe inset, rounded joins/caps, consistent optical weight)
/// plus smart luminance-preserving monochrome conversion and shell-frame auto-cropping.
/// </summary>
public static class BuiltInIcons
{
    public const string Prefix = "builtin:";

    public static readonly IReadOnlyList<BuiltInIconDescriptor> All =
    [
        // AI Dock marks
        new("openai", "ChatGPT / OpenAI", "ChatGPT / OpenAI"),
        new("gemini", "Gemini", "Gemini"),
        new("claude", "Claude", "Claude"),
        new("grok", "Grok", "Grok"),
        new("perplexity", "Perplexity", "Perplexity"),

        // Material Symbols Rounded (files, system, media, dev)
        new("description", "Документ (.txt)", "Document (.txt)"),
        new("draft", "Файл", "File"),
        new("pdf", "PDF", "PDF"),
        new("folder", "Папка", "Folder"),
        new("folder_zip", "Архив", "Archive"),
        new("image", "Изображение", "Image"),
        new("music", "Аудио", "Audio"),
        new("movie", "Видео", "Video"),
        new("table", "Таблица", "Spreadsheet"),
        new("globe", "Браузер / Ссылка", "Browser / URL"),
        new("terminal", "Терминал", "Terminal"),
        new("code", "Код", "Code"),
        new("tune", "Настройки", "Settings"),
        new("mail", "Почта", "Mail"),
        new("gamepad", "Игры", "Games"),
        new("bolt", "Быстрое действие", "Quick Action")
    ];

    public static bool IsBuiltIn(string? iconPath) =>
        !string.IsNullOrWhiteSpace(iconPath) &&
        iconPath.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    public static string GetId(string iconPath) =>
        IsBuiltIn(iconPath) ? iconPath[Prefix.Length..].Trim().ToLowerInvariant() : string.Empty;

    public static string MakePath(string id) => $"{Prefix}{id.Trim().ToLowerInvariant()}";

    /// <summary>
    /// Returns the appropriate Material Symbols Rounded built-in icon ID for generic files,
    /// directories, and web links (NOT for custom .exe/.lnk/.url games or apps that ship their own artwork).
    /// Returns null when the item should keep its real application icon.
    /// </summary>
    public static string? ResolveMaterialSymbolForTarget(string targetPath)
    {
        if (string.IsNullOrWhiteSpace(targetPath)) return null;
        string trimmed = Environment.ExpandEnvironmentVariables(targetPath.Trim().Trim('"'));

        // Keep real icons for apps / shortcuts / Store AUMIDs
        if (trimmed.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            return null;

        // Direct web URLs
        if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            {
                string host = uri.Host.ToLowerInvariant();
                if (host.Contains("chatgpt.com") || host.Contains("openai.com")) return "openai";
                if (host.Contains("gemini.google.com")) return "gemini";
                if (host.Contains("claude.ai")) return "claude";
                if (host.Contains("grok.com")) return "grok";
                if (host.Contains("perplexity.ai")) return "perplexity";
            }
            return "globe";
        }

        // Plain Windows directories
        if (Directory.Exists(trimmed))
            return "folder";

        // Map standard non-executable file extensions to Material Symbols Rounded
        string ext = Path.GetExtension(trimmed).ToLowerInvariant();
        return ext switch
        {
            ".exe" or ".lnk" or ".url" or ".appref-ms" => null, // preserve real custom app/game icon!
            ".txt" or ".md" or ".log" or ".rtf" or ".nfo" or ".doc" or ".docx" or ".odt" => "description",
            ".pdf" => "pdf",
            ".xls" or ".xlsx" or ".ods" or ".csv" => "table",
            ".png" or ".jpg" or ".jpeg" or ".webp" or ".gif" or ".bmp" or ".svg" or ".ico" => "image",
            ".mp3" or ".wav" or ".flac" or ".ogg" or ".m4a" or ".aac" or ".wma" => "music",
            ".mp4" or ".mkv" or ".avi" or ".mov" or ".webm" or ".wmv" => "movie",
            ".zip" or ".rar" or ".7z" or ".tar" or ".gz" or ".xz" or ".iso" => "folder_zip",
            ".cs" or ".js" or ".ts" or ".tsx" or ".jsx" or ".py" or ".cpp" or ".c" or ".h" or ".hpp"
                or ".java" or ".go" or ".rs" or ".json" or ".xml" or ".html" or ".css" or ".sql" => "code",
            ".bat" or ".cmd" or ".ps1" or ".sh" => "terminal",
            ".ini" or ".cfg" or ".conf" or ".yaml" or ".yml" or ".toml" => "tune",
            "" => null,
            _ => "draft"
        };
    }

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
                dc.DrawGeometry(brush, null, ParseInvariant(
                    "M 12,2.5 C 12.7,8.4 15.6,11.3 21.5,12 C 15.6,12.7 12.7,15.6 12,21.5 C 11.3,15.6 8.4,12.7 2.5,12 C 8.4,11.3 11.3,8.4 12,2.5 Z"));
                break;

            case "claude":
                DrawClaudeStarburst(dc, brush);
                break;

            case "grok":
                DrawGrokGlyph(dc, brush);
                break;

            case "perplexity":
                DrawPerplexityGlyph(dc, brush);
                break;

            // Material Symbols Rounded: description (document sheet with folded corner & text lines)
            case "description":
            {
                var p = MakePen(brush, 1.55);
                dc.DrawGeometry(null, p, ParseInvariant(
                    "M 6.5,3 L 13.5,3 L 18.5,8 L 18.5,19.5 C 18.5,20.3 17.8,21 17,21 L 6.5,21 C 5.7,21 5,20.3 5,19.5 L 5,4.5 C 5,3.7 5.7,3 6.5,3 Z"));
                dc.DrawGeometry(null, p, ParseInvariant("M 13.2,3.2 L 13.2,8.2 L 18.2,8.2"));
                dc.DrawLine(p, new Point(8.3, 12.2), new Point(15.2, 12.2));
                dc.DrawLine(p, new Point(8.3, 15.2), new Point(15.2, 15.2));
                dc.DrawLine(p, new Point(8.3, 18.0), new Point(12.6, 18.0));
                break;
            }

            // Material Symbols Rounded: draft (clean blank sheet with folded corner)
            case "draft":
            {
                var p = MakePen(brush, 1.55);
                dc.DrawGeometry(null, p, ParseInvariant(
                    "M 6.5,3 L 13.5,3 L 18.5,8 L 18.5,19.5 C 18.5,20.3 17.8,21 17,21 L 6.5,21 C 5.7,21 5,20.3 5,19.5 L 5,4.5 C 5,3.7 5.7,3 6.5,3 Z"));
                dc.DrawGeometry(null, p, ParseInvariant("M 13.2,3.2 L 13.2,8.2 L 18.2,8.2"));
                break;
            }

            // Material Symbols Rounded: pdf (document with clean PDF badge lines)
            case "pdf":
            {
                var p = MakePen(brush, 1.55);
                dc.DrawGeometry(null, p, ParseInvariant(
                    "M 6.5,3 L 13.5,3 L 18.5,8 L 18.5,19.5 C 18.5,20.3 17.8,21 17,21 L 6.5,21 C 5.7,21 5,20.3 5,19.5 L 5,4.5 C 5,3.7 5.7,3 6.5,3 Z"));
                dc.DrawGeometry(null, p, ParseInvariant("M 13.2,3.2 L 13.2,8.2 L 18.2,8.2"));
                var ft = new FormattedText(
                    "PDF",
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Windows.FlowDirection.LeftToRight,
                    new Typeface(new System.Windows.Media.FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                    5.3,
                    brush,
                    1.0);
                dc.DrawText(ft, new Point(11.75 - ft.Width / 2.0, 12.1));
                break;
            }

            // Material Symbols Rounded: folder
            case "folder":
            {
                var p = MakePen(brush, 1.6);
                dc.DrawGeometry(null, p, ParseInvariant(
                    "M 4.6,5.5 L 9.5,5.5 L 11.4,7.6 L 19.4,7.6 C 20.3,7.6 21,8.3 21,9.2 L 21,17.4 C 21,18.3 20.3,19 19.4,19 L 4.6,19 C 3.7,19 3,18.3 3,17.4 L 3,7.1 C 3,6.2 3.7,5.5 4.6,5.5 Z"));
                break;
            }

            // Material Symbols Rounded: folder_zip (folder with zipper teeth)
            case "folder_zip":
            {
                var p = MakePen(brush, 1.55);
                dc.DrawGeometry(null, p, ParseInvariant(
                    "M 4.6,5.5 L 9.5,5.5 L 11.4,7.6 L 19.4,7.6 C 20.3,7.6 21,8.3 21,9.2 L 21,17.4 C 21,18.3 20.3,19 19.4,19 L 4.6,19 C 3.7,19 3,18.3 3,17.4 L 3,7.1 C 3,6.2 3.7,5.5 4.6,5.5 Z"));
                dc.DrawRectangle(brush, null, new Rect(13.2, 8.6, 2.0, 1.8));
                dc.DrawRectangle(brush, null, new Rect(15.2, 10.6, 2.0, 1.8));
                dc.DrawRectangle(brush, null, new Rect(13.2, 12.6, 2.0, 1.8));
                dc.DrawRectangle(brush, null, new Rect(15.2, 14.6, 2.0, 1.8));
                break;
            }

            // Material Symbols Rounded: image (rounded photo frame + mountain + sun)
            case "image":
            {
                var p = MakePen(brush, 1.55);
                dc.DrawRoundedRectangle(null, p, new Rect(3.5, 4.5, 17, 15), 2.8, 2.8);
                dc.DrawEllipse(brush, null, new Point(8.6, 9.2), 1.4, 1.4);
                dc.DrawGeometry(null, p, ParseInvariant("M 4.5,17.5 L 9.2,12.8 L 12.5,15.8 L 15.6,12.2 L 19.5,17.2"));
                break;
            }

            // Material Symbols Rounded: music_note
            case "music":
            {
                var p = MakePen(brush, 1.7);
                dc.DrawGeometry(null, p, ParseInvariant("M 9.5,17.0 L 9.5,6.5 L 18.5,4.8 L 18.5,15.4"));
                dc.DrawEllipse(brush, null, new Point(7.4, 17.5), 2.6, 2.0);
                dc.DrawEllipse(brush, null, new Point(16.4, 15.9), 2.6, 2.0);
                break;
            }

            // Material Symbols Rounded: movie (rounded film strip frame)
            case "movie":
            {
                var p = MakePen(brush, 1.55);
                dc.DrawRoundedRectangle(null, p, new Rect(3.2, 5.0, 17.6, 14.0), 2.5, 2.5);
                dc.DrawLine(p, new Point(7.4, 5.2), new Point(7.4, 18.8));
                dc.DrawLine(p, new Point(16.6, 5.2), new Point(16.6, 18.8));
                dc.DrawLine(p, new Point(3.5, 9.6), new Point(7.2, 9.6));
                dc.DrawLine(p, new Point(3.5, 14.4), new Point(7.2, 14.4));
                dc.DrawLine(p, new Point(16.8, 9.6), new Point(20.5, 9.6));
                dc.DrawLine(p, new Point(16.8, 14.4), new Point(20.5, 14.4));
                break;
            }

            // Material Symbols Rounded: table_chart
            case "table":
            {
                var p = MakePen(brush, 1.55);
                dc.DrawRoundedRectangle(null, p, new Rect(3.5, 4.5, 17, 15), 2.6, 2.6);
                dc.DrawLine(p, new Point(3.8, 9.4), new Point(20.2, 9.4));
                dc.DrawLine(p, new Point(9.4, 9.6), new Point(9.4, 19.2));
                dc.DrawLine(p, new Point(14.8, 9.6), new Point(14.8, 19.2));
                dc.DrawLine(p, new Point(3.8, 14.4), new Point(20.2, 14.4));
                break;
            }

            // Material Symbols Rounded: tune (sliders)
            case "tune":
            {
                var p = MakePen(brush, 1.55);
                dc.DrawLine(p, new Point(4, 7.5), new Point(8.5, 7.5));
                dc.DrawEllipse(null, p, new Point(10.8, 7.5), 2.1, 2.1);
                dc.DrawLine(p, new Point(13.1, 7.5), new Point(20, 7.5));

                dc.DrawLine(p, new Point(4, 16.5), new Point(11.5, 16.5));
                dc.DrawEllipse(null, p, new Point(13.8, 16.5), 2.1, 2.1);
                dc.DrawLine(p, new Point(16.1, 16.5), new Point(20, 16.5));
                break;
            }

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
                var p = MakePen(brush, 1.8);
                dc.DrawGeometry(null, p, ParseInvariant("M 5,7 L 10.5,12 L 5,17"));
                dc.DrawLine(p, new Point(12.2, 17), new Point(19.2, 17));
                break;
            }

            case "code":
            {
                var p = MakePen(brush, 1.7);
                dc.DrawGeometry(null, p, ParseInvariant("M 8.5,7.2 L 3.8,12 L 8.5,16.8"));
                dc.DrawGeometry(null, p, ParseInvariant("M 15.5,7.2 L 20.2,12 L 15.5,16.8"));
                dc.DrawLine(p, new Point(13.4, 5.8), new Point(10.6, 18.2));
                break;
            }

            case "mail":
            {
                var p = MakePen(brush, 1.55);
                dc.DrawRoundedRectangle(null, p, new Rect(3.2, 5.8, 17.6, 12.4), 2.5, 2.5);
                dc.DrawGeometry(null, p, ParseInvariant("M 4.2,7.2 L 12,13.1 L 19.8,7.2"));
                break;
            }

            case "gamepad":
            {
                var p = MakePen(brush, 1.55);
                dc.DrawGeometry(null, p, ParseInvariant(
                    "M 6.8,8.5 L 17.2,8.5 C 19.5,8.5 21,10.6 21,13.2 C 21,15.8 19.8,17.8 18.1,17.8 C 16.9,17.8 16.1,16.7 15.1,15.8 L 8.9,15.8 C 7.9,16.7 7.1,17.8 5.9,17.8 C 4.2,17.8 3,15.8 3,13.2 C 3,10.6 4.5,8.5 6.8,8.5 Z"));
                dc.DrawLine(p, new Point(6.6, 12.2), new Point(9.4, 12.2));
                dc.DrawLine(p, new Point(8.0, 10.8), new Point(8.0, 13.6));
                dc.DrawEllipse(brush, null, new Point(15.2, 11.4), 0.9, 0.9);
                dc.DrawEllipse(brush, null, new Point(17.1, 13.1), 0.9, 0.9);
                break;
            }

            case "bolt":
                dc.DrawGeometry(brush, null, ParseInvariant("M 13.4,2.5 L 5.2,13.2 L 11.4,13.2 L 10.4,21.5 L 18.8,10.6 L 12.6,10.6 Z"));
                break;

            default:
            {
                var p = MakePen(brush, 1.6);
                dc.DrawEllipse(null, p, new Point(12, 12), 7.5, 7.5);
                break;
            }
        }
    }

    private static Geometry ParseInvariant(string pathData)
    {
        var g = Geometry.Parse(pathData);
        if (g.CanFreeze) g.Freeze();
        return g;
    }

    private static void DrawOpenAiKnot(DrawingContext dc, System.Windows.Media.Brush brush)
    {
        var pen = MakePen(brush, 1.48);
        for (int i = 0; i < 6; i++)
        {
            double angle = i * 60.0 - 90.0;
            dc.PushTransform(new RotateTransform(angle, 12, 12));
            dc.DrawGeometry(null, pen, ParseInvariant("M 9.9,8.75 L 13.3,6.55 C 15.65,5.05 18.4,6.75 18.4,9.5 L 18.4,13.15"));
            dc.Pop();
        }
    }

    private static void DrawClaudeStarburst(DrawingContext dc, System.Windows.Media.Brush brush)
    {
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
                ctx.ArcTo(new Point(12 + hw, 12 - len + hw), new Size(hw, hw), 0, false, SweepDirection.Clockwise, false, false);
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
        var ringPen = MakePen(brush, 2.25);
        dc.DrawArcCompat(ringPen, new Point(12, 12), 6.2, -26, 116);
        dc.DrawArcCompat(ringPen, new Point(12, 12), 6.2, 154, 296);
        dc.DrawGeometry(brush, null, ParseInvariant("M 4.0,20.0 L 10.7,11.9 L 20.0,4.0 L 13.3,12.1 Z"));
    }

    private static void DrawPerplexityGlyph(DrawingContext dc, System.Windows.Media.Brush brush)
    {
        var p = MakePen(brush, 1.30);
        dc.DrawLine(p, new Point(12, 3.2), new Point(12, 20.8));
        dc.DrawGeometry(null, p, ParseInvariant("M 12,10.2 L 6.8,4.0 L 6.8,9.0"));
        dc.DrawGeometry(null, p, ParseInvariant("M 12,10.2 L 17.2,4.0 L 17.2,9.0"));
        dc.DrawGeometry(null, p, ParseInvariant("M 12,10.2 L 5.0,10.2 L 5.0,15.2 L 6.8,15.2"));
        dc.DrawGeometry(null, p, ParseInvariant("M 12,10.2 L 19.0,10.2 L 19.0,15.2 L 17.2,15.2"));
        dc.DrawGeometry(null, p, ParseInvariant("M 12,10.2 L 6.8,15.2 L 6.8,20.2 L 12,14.8"));
        dc.DrawGeometry(null, p, ParseInvariant("M 12,10.2 L 17.2,15.2 L 17.2,20.2 L 12,14.8"));
    }

    /// <summary>
    /// Detects and trims Windows Shell's legacy tiny-icon-inside-a-thin-border frame
    /// (e.g. MSI Afterburner.lnk returning a 40px emblem centered inside a 128px hollow square).
    /// </summary>
    public static BitmapSource TrimLegacyShellFrame(BitmapSource source)
    {
        try
        {
            var fmt = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            int w = fmt.PixelWidth;
            int h = fmt.PixelHeight;
            if (w < 48 || h < 48) return source;

            int stride = w * 4;
            byte[] pixels = new byte[stride * h];
            fmt.CopyPixels(pixels, stride, 0);

            // Check if the icon has an overwhelmingly transparent interior frame (>= 65% transparent)
            int transpCount = 0;
            for (int i = 3; i < pixels.Length; i += 4)
            {
                if (pixels[i] < 24) transpCount++;
            }
            if (transpCount < w * h * 0.65)
                return source;

            // Find tight bounding box of the real inner artwork, ignoring thin outer box pixels in the outer 12%
            int marginX = Math.Max(4, w / 8);
            int marginY = Math.Max(4, h / 8);
            int minX = w, minY = h, maxX = -1, maxY = -1;

            for (int y = marginY; y < h - marginY; y++)
            {
                int rowOff = y * stride;
                for (int x = marginX; x < w - marginX; x++)
                {
                    if (pixels[rowOff + x * 4 + 3] > 32)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }

            if (maxX <= minX || maxY <= minY) return source;

            int boxW = maxX - minX + 1;
            int boxH = maxY - minY + 1;
            // Only zoom when the actual emblem occupies less than ~55% of the canvas
            if (boxW >= w * 0.58 && boxH >= h * 0.58)
                return source;

            int side = Math.Max(boxW, boxH);
            int padPx = Math.Max(2, (int)Math.Round(side * 0.08));
            int cropSize = Math.Min(Math.Min(w, h), side + padPx * 2);
            int cx = (minX + maxX) / 2;
            int cy = (minY + maxY) / 2;
            int cropX = Math.Clamp(cx - cropSize / 2, 0, w - cropSize);
            int cropY = Math.Clamp(cy - cropSize / 2, 0, h - cropSize);

            var cropped = new CroppedBitmap(source, new Int32Rect(cropX, cropY, cropSize, cropSize));
            cropped.Freeze();

            // Gently sharpen small legacy emblems (e.g. 48x48 MSI Afterburner) so upscaling stays crisp
            return cropSize <= 64 ? ApplySubtleSharpen(cropped) : cropped;
        }
        catch
        {
            return source;
        }
    }

    private static BitmapSource ApplySubtleSharpen(BitmapSource source)
    {
        try
        {
            var fmt = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            int w = fmt.PixelWidth;
            int h = fmt.PixelHeight;
            if (w < 8 || h < 8) return source;

            int stride = w * 4;
            byte[] src = new byte[stride * h];
            byte[] dst = new byte[stride * h];
            fmt.CopyPixels(src, stride, 0);
            Array.Copy(src, dst, src.Length);

            // Mild 3x3 unsharp kernel (preserves natural edges without harsh halos)
            const double strength = 0.35;
            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    int idx = y * stride + x * 4;
                    if (src[idx + 3] < 16) continue;

                    for (int c = 0; c < 3; c++)
                    {
                        double center = src[idx + c];
                        double avg = (
                            src[((y - 1) * stride + x * 4) + c] +
                            src[((y + 1) * stride + x * 4) + c] +
                            src[(y * stride + (x - 1) * 4) + c] +
                            src[(y * stride + (x + 1) * 4) + c]) * 0.25;
                        double val = center + (center - avg) * strength;
                        dst[idx + c] = (byte)Math.Round(Math.Clamp(val, 0.0, 255.0));
                    }
                }
            }

            var result = BitmapSource.Create(w, h, fmt.DpiX, fmt.DpiY, PixelFormats.Bgra32, null, dst, stride);
            result.Freeze();
            return result;
        }
        catch
        {
            return source;
        }
    }

    /// <summary>
    /// Smart luminance-preserving monochrome conversion:
    /// - Simple flat 1-color vector logos with transparency become crisp flat tint silhouettes.
    /// - Detailed app/game artwork (Frostpunk, MSI Afterburner, PulseSync, Steam games, avatars)
    ///   preserves ALL internal detail and shading via contrast-enhanced tonal monochrome
    ///   instead of blowing out into solid white blobs!
    /// </summary>
    /// <summary>
    /// Harmonizes every color in an icon into Google's Material 3 / Material You pastel tonal palette:
    /// - Neon greens (MSI Afterburner, Spotify) -> soft M3 Sage green
    /// - Icy/bright blues (Frostpunk, Steam) -> soft M3 Glacier / Periwinkle blue
    /// - Hot pinks/reds (PUKEY GODDESS, YouTube) -> soft M3 Dusty Rose / Terracotta
    /// - Bright yellows/oranges -> soft M3 Warm Sand / Beige
    /// - Purples (Discord, Twitch) -> soft M3 Soft Lavender
    /// - Neutrals (PulseSync, text) -> crisp velvety M3 neutral
    /// Preserves 100% of internal detail, shading, and anti-aliasing with zero grayscale flatness!
    /// </summary>
    public static ImageSource HarmonizeToMaterialYou(ImageSource source, Color? neutralHighlight = null)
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

            var neutralHi = neutralHighlight ?? Color.FromRgb(236, 234, 232);
            bool isDarkSurface = (0.299 * neutralHi.R + 0.587 * neutralHi.G + 0.114 * neutralHi.B) > 128;

            // Smooth M3 hue anchors (degrees) + target pastel saturation cap
            (double Hue, double TargetHue, double SatCap)[] anchors =
            [
                (0.0,   354.0, 0.36), // Red -> Dusty Rose / Clay
                (30.0,  34.0,  0.34), // Orange -> Warm Terracotta / Sand
                (58.0,  46.0,  0.30), // Yellow -> Muted Warm Beige / Gold
                (125.0, 140.0, 0.32), // Green (MSI Afterburner!) -> Material You Sage
                (180.0, 168.0, 0.28), // Teal/Cyan -> Soft Eucalyptus
                (208.0, 206.0, 0.30), // Ice Blue (Frostpunk!) -> M3 Glacier Blue
                (238.0, 224.0, 0.32), // Blue -> M3 Periwinkle
                (280.0, 272.0, 0.30), // Purple -> M3 Soft Lavender
                (332.0, 344.0, 0.36)  // Hot Pink (PUKEY GODDESS!) -> M3 Dusty Rose
            ];

            for (int i = 0; i < pixels.Length; i += 4)
            {
                byte b = pixels[i];
                byte g = pixels[i + 1];
                byte r = pixels[i + 2];
                byte a = pixels[i + 3];
                if (a == 0) continue;

                RgbToHsl(r / 255.0, g / 255.0, b / 255.0, out double hue, out double sat, out double lum);

                // Near-neutral pixels keep clean crisp tone matching the folder surface
                if (sat < 0.10)
                {
                    double l = Math.Clamp((lum - 0.5) * 1.08 + 0.5, 0.0, 1.0);
                    double mappedL = isDarkSurface ? (0.04 + l * 0.90) : (0.05 + l * 0.88);
                    double nr = mappedL * (0.94 + 0.06 * (neutralHi.R / 255.0));
                    double ng = mappedL * (0.94 + 0.06 * (neutralHi.G / 255.0));
                    double nb = mappedL * (0.94 + 0.06 * (neutralHi.B / 255.0));
                    pixels[i] = (byte)Math.Round(Math.Clamp(nb, 0, 1) * 255);
                    pixels[i + 1] = (byte)Math.Round(Math.Clamp(ng, 0, 1) * 255);
                    pixels[i + 2] = (byte)Math.Round(Math.Clamp(nr, 0, 1) * 255);
                    continue;
                }

                // Circular smooth weighting across M3 tonal anchors (zero banding!)
                double sinSum = 0, cosSum = 0, satCapSum = 0, wSum = 0;
                foreach (var anchor in anchors)
                {
                    double dist = CircularHueDistance(hue, anchor.Hue);
                    double weight = Math.Exp(-(dist * dist) / (2.0 * 28.0 * 28.0));
                    double rad = anchor.TargetHue * Math.PI / 180.0;
                    sinSum += Math.Sin(rad) * weight;
                    cosSum += Math.Cos(rad) * weight;
                    satCapSum += anchor.SatCap * weight;
                    wSum += weight;
                }

                double targetHue = wSum > 0 ? Math.Atan2(sinSum, cosSum) * 180.0 / Math.PI : hue;
                if (targetHue < 0) targetHue += 360.0;
                double satCap = wSum > 0 ? satCapSum / wSum : 0.30;

                // Blend hue strongly (75%) toward M3 anchor while keeping subtle natural gradient
                double outHue = LerpHue(hue, targetHue, 0.78);

                // Compress harsh neon saturation smoothly into cohesive pastel Material You tone
                double outSat = Math.Min(sat, satCap) * 0.65 + Math.Tanh(sat * 1.4) * satCap * 0.52;
                outSat = Math.Clamp(outSat, 0.08, Math.Min(0.46, satCap + 0.08));

                // Balance lightness so greens/pinks/blues sit harmoniously without glowing neon
                double outLum = isDarkSurface
                    ? Math.Clamp(0.14 + lum * 0.74, 0.12, 0.88)
                    : Math.Clamp(0.10 + lum * 0.74, 0.08, 0.84);

                HslToRgb(outHue, outSat, outLum, out double rr, out double gg, out double bb);
                pixels[i] = (byte)Math.Round(Math.Clamp(bb, 0, 1) * 255);
                pixels[i + 1] = (byte)Math.Round(Math.Clamp(gg, 0, 1) * 255);
                pixels[i + 2] = (byte)Math.Round(Math.Clamp(rr, 0, 1) * 255);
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

    private static double CircularHueDistance(double a, double b)
    {
        double d = Math.Abs(a - b) % 360.0;
        return d > 180.0 ? 360.0 - d : d;
    }

    private static double LerpHue(double from, double to, double t)
    {
        double diff = ((to - from + 540.0) % 360.0) - 180.0;
        double h = (from + diff * t) % 360.0;
        return h < 0 ? h + 360.0 : h;
    }

    private static void RgbToHsl(double r, double g, double b, out double h, out double s, out double l)
    {
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;
        l = (max + min) * 0.5;

        if (delta < 1e-6)
        {
            h = 0;
            s = 0;
            return;
        }

        s = l > 0.5 ? delta / (2.0 - max - min) : delta / (max + min);

        if (Math.Abs(max - r) < 1e-6)
            h = 60.0 * (((g - b) / delta) % 6.0);
        else if (Math.Abs(max - g) < 1e-6)
            h = 60.0 * (((b - r) / delta) + 2.0);
        else
            h = 60.0 * (((r - g) / delta) + 4.0);

        if (h < 0) h += 360.0;
    }

    private static void HslToRgb(double h, double s, double l, out double r, out double g, out double b)
    {
        double c = (1.0 - Math.Abs(2.0 * l - 1.0)) * s;
        double x = c * (1.0 - Math.Abs(((h / 60.0) % 2.0) - 1.0));
        double m = l - c * 0.5;

        double rp = 0, gp = 0, bp = 0;
        if (h < 60) { rp = c; gp = x; }
        else if (h < 120) { rp = x; gp = c; }
        else if (h < 180) { gp = c; bp = x; }
        else if (h < 240) { gp = x; bp = c; }
        else if (h < 300) { rp = x; bp = c; }
        else { rp = c; bp = x; }

        r = rp + m;
        g = gp + m;
        b = bp + m;
    }

    public static ImageSource ToMonochrome(ImageSource source, Color tintColor, Color? shadowColor = null)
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
            int opaqueCount = 0;
            double sumLum = 0;
            double sumLumSq = 0;

            for (int i = 0; i < pixels.Length; i += 4)
            {
                byte a = pixels[i + 3];
                if (a < 40)
                {
                    transparentCount++;
                    continue;
                }
                if (a > 120)
                {
                    double lum = 0.299 * pixels[i + 2] + 0.587 * pixels[i + 1] + 0.114 * pixels[i];
                    sumLum += lum;
                    sumLumSq += lum * lum;
                    opaqueCount++;
                }
            }

            double meanLum = opaqueCount > 0 ? sumLum / opaqueCount : 128;
            double variance = opaqueCount > 0 ? Math.Max(0, sumLumSq / opaqueCount - meanLum * meanLum) : 0;
            double stdDev = Math.Sqrt(variance);

            bool hasAlphaCutout = transparentCount >= total * 0.12;
            bool isTrulyFlatGlyph = hasAlphaCutout && stdDev < 18.0;
            bool isDarkHighlight = (0.299 * tintColor.R + 0.587 * tintColor.G + 0.114 * tintColor.B) < 95;

            Color low = shadowColor ?? (isDarkHighlight
                ? Color.FromRgb(10, 11, 14)
                : Color.FromRgb(26, 28, 34));
            Color high = tintColor;

            // For dark "Black" icon mode on light tiles, invert highlight/shadow direction so
            // dark artwork stays crisp and readable without collapsing into a black silhouette.
            if (isDarkHighlight)
            {
                low = Color.FromRgb(14, 16, 20);
                high = Color.FromRgb(210, 214, 222);
            }

            for (int i = 0; i < pixels.Length; i += 4)
            {
                byte b = pixels[i];
                byte g = pixels[i + 1];
                byte r = pixels[i + 2];
                byte a = pixels[i + 3];
                if (a == 0) continue;

                if (isTrulyFlatGlyph)
                {
                    pixels[i] = tintColor.B;
                    pixels[i + 1] = tintColor.G;
                    pixels[i + 2] = tintColor.R;
                    pixels[i + 3] = a;
                }
                else
                {
                    // Rich duotone gradient mapping: deep shadow -> tinted highlight (never boring flat B&W!)
                    double lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
                    double t = Math.Clamp((lum - 0.5) * 1.18 + 0.5, 0.0, 1.0);

                    double tr = low.R + (high.R - low.R) * t;
                    double tg = low.G + (high.G - low.G) * t;
                    double tb = low.B + (high.B - low.B) * t;

                    pixels[i] = (byte)Math.Round(Math.Clamp(tb, 0, 255));
                    pixels[i + 1] = (byte)Math.Round(Math.Clamp(tg, 0, 255));
                    pixels[i + 2] = (byte)Math.Round(Math.Clamp(tr, 0, 255));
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
        fig.Segments.Add(new ArcSegment(endPt, new Size(radius, radius), 0, isLargeArc, SweepDirection.Clockwise, true));
        var geom = new PathGeometry([fig]);
        geom.Freeze();
        dc.DrawGeometry(null, pen, geom);
    }
}
