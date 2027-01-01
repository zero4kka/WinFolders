using System.Text.Json.Serialization;

namespace WinFolders.Models;

public class AppConfig
{
    public bool LockPositions { get; set; } = false;
    public bool SnapToWindowsGrid { get; set; } = true;
    public int LiquidGlassFps { get; set; } = 60;
    public bool LiquidGlassVSyncMigrated { get; set; } = false;
    public bool PauseLiquidGlassInFullscreen { get; set; } = true;
    public bool EnableOverlayHotkey { get; set; } = true;
    public bool AutoCheckUpdates { get; set; } = true;
    public string Language { get; set; } = "auto";
    public List<FolderModel> Folders { get; set; } = [];
}

public readonly record struct MaterialPalette(
    System.Windows.Media.Color SurfaceContainer,
    System.Windows.Media.Color SurfaceContainerHigh,
    System.Windows.Media.Color TileHover,
    System.Windows.Media.Color OutlineVariant,
    System.Windows.Media.Color OnSurface,
    System.Windows.Media.Color Accent);

public class FolderModel
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Приложения";

    public double Left { get; set; } = 120;
    public double Top { get; set; } = 120;

    public int Columns { get; set; } = 2;
    public int Rows { get; set; } = 2;

    public double CellSize { get; set; } = 90;
    public double CellSpacing { get; set; } = 12;
    public double Padding { get; set; } = 16;
    public double CornerRadius { get; set; } = 28;

    public string BackgroundHex { get; set; } = "#121216";

    /// <summary>
    /// Opacity from 0.0 (fully transparent) to 1.0 (solid opaque).
    /// </summary>
    public double BackgroundOpacity { get; set; } = 0.30;

    /// <summary>
    /// Controls outer glass rim highlight & subtle border (formerly BlurEnabled).
    /// </summary>
    public bool ShowRimAndBorder { get; set; } = true;

    /// <summary>
    /// Backwards-compatible legacy property setter for old v1.0 config.json files.
    /// Not serialized to new configs.
    /// </summary>
    [JsonPropertyName("BlurEnabled")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? LegacyBlurEnabled
    {
        get => null;
        set
        {
            if (value.HasValue) ShowRimAndBorder = value.Value;
        }
    }

    public bool LiquidGlassEnabled { get; set; } = true;
    public bool MaterialYouStyle { get; set; } = false;
    public double LiquidGlassRefraction { get; set; } = 20.0;
    public double LiquidGlassBlur { get; set; } = 3.0;
    public double LiquidGlassRim { get; set; } = 0.85;
    public bool ShowTileBackground { get; set; } = true;
    public double TileOpacity { get; set; } = 0.16;
    public bool MonochromeIcons { get; set; } = false;
    public string IconColorMode { get; set; } = "auto";
    public bool ShowFolderTitle { get; set; } = false;

    public List<ShortcutItem> Items { get; set; } = [];

    /// <summary>
    /// Copies visual appearance & Liquid Glass tuning from another folder without altering position or shortcuts.
    /// </summary>
    public void CopyStyleFrom(FolderModel source)
    {
        Columns = source.Columns;
        Rows = source.Rows;
        CellSize = source.CellSize;
        CellSpacing = source.CellSpacing;
        Padding = source.Padding;
        CornerRadius = source.CornerRadius;
        BackgroundHex = source.BackgroundHex;
        BackgroundOpacity = source.BackgroundOpacity;
        ShowRimAndBorder = source.ShowRimAndBorder;
        LiquidGlassEnabled = source.LiquidGlassEnabled;
        MaterialYouStyle = source.MaterialYouStyle;
        LiquidGlassRefraction = source.LiquidGlassRefraction;
        LiquidGlassBlur = source.LiquidGlassBlur;
        LiquidGlassRim = source.LiquidGlassRim;
        ShowTileBackground = source.ShowTileBackground;
        TileOpacity = source.TileOpacity;
        MonochromeIcons = source.MonochromeIcons;
        IconColorMode = source.IconColorMode;
        ShowFolderTitle = source.ShowFolderTitle;
    }

    [JsonIgnore]
    public double ComputedWidth => Padding * 2 + Columns * CellSize + Math.Max(0, Columns - 1) * CellSpacing;

    [JsonIgnore]
    public double ComputedHeight =>
        Padding * 2 + Rows * CellSize + Math.Max(0, Rows - 1) * CellSpacing + (ShowFolderTitle ? 24 : 0);

    public System.Windows.Media.Color ParseBackgroundColor()
    {
        try
        {
            if (System.Windows.Media.ColorConverter.ConvertFromString(BackgroundHex) is System.Windows.Media.Color c)
            {
                return c;
            }
        }
        catch { }
        return System.Windows.Media.Color.FromRgb(18, 18, 22);
    }

    /// <summary>
    /// Returns the duotone (Highlight, Shadow) color pair for monochrome icons based on IconColorMode.
    /// When NeedsLightTile is true, dark folders automatically use a soft light tile chip so black icons stay crisp.
    /// </summary>
    public (System.Windows.Media.Color Highlight, System.Windows.Media.Color Shadow, bool NeedsLightTile) GetIconPalette()
    {
        bool isLight = IsLightTheme();
        string mode = (IconColorMode ?? "auto").Trim().ToLowerInvariant();

        return mode switch
        {
            "beige" => (
                System.Windows.Media.Color.FromRgb(236, 214, 184), // warm sand highlight
                System.Windows.Media.Color.FromRgb(64, 48, 34),    // deep espresso shadow
                false),
            "gray" => (
                System.Windows.Media.Color.FromRgb(186, 194, 206), // cool matte silver-gray
                System.Windows.Media.Color.FromRgb(48, 53, 62),    // slate shadow
                false),
            "black" => (
                System.Windows.Media.Color.FromRgb(24, 26, 31),    // crisp obsidian black
                System.Windows.Media.Color.FromRgb(10, 11, 14),    // deep ink
                !isLight),
            "sage" => (
                System.Windows.Media.Color.FromRgb(182, 214, 190), // Pixel pastel sage
                System.Windows.Media.Color.FromRgb(34, 54, 40),    // deep forest shadow
                false),
            _ => MaterialYouStyle
                ? (GetMaterialPalette().OnSurface,
                    isLight ? System.Windows.Media.Color.FromRgb(18, 18, 22) : System.Windows.Media.Color.FromRgb(32, 34, 40),
                    false)
                : (isLight ? System.Windows.Media.Color.FromRgb(24, 24, 28) : System.Windows.Media.Color.FromRgb(236, 238, 242),
                    isLight ? System.Windows.Media.Color.FromRgb(10, 10, 12) : System.Windows.Media.Color.FromRgb(26, 28, 32),
                    false)
        };
    }

    public bool IsLightTheme()
    {
        var c = ParseBackgroundColor();
        double luminance = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
        return luminance > 0.62;
    }

    /// <summary>
    /// Computes a harmonious Material 3 / Material You tonal palette derived directly from BackgroundHex.
    /// </summary>
    public MaterialPalette GetMaterialPalette()
    {
        var seed = ParseBackgroundColor();
        bool isLight = IsLightTheme();

        static System.Windows.Media.Color Mix(System.Windows.Media.Color a, System.Windows.Media.Color b, double t) =>
            System.Windows.Media.Color.FromRgb(
                (byte)Math.Round(a.R + (b.R - a.R) * t),
                (byte)Math.Round(a.G + (b.G - a.G) * t),
                (byte)Math.Round(a.B + (b.B - a.B) * t));

        var white = System.Windows.Media.Color.FromRgb(255, 255, 255);
        var black = System.Windows.Media.Color.FromRgb(0, 0, 0);

        if (isLight)
        {
            // Keep warm beige / sage hues rich and unmistakable (Pixel Material You style)
            var surface = Mix(seed, System.Windows.Media.Color.FromRgb(246, 244, 240), 0.14);
            var surfaceHigh = Mix(surface, black, 0.075);
            var tileHover = Mix(surface, black, 0.165);
            var outline = System.Windows.Media.Color.FromArgb(62, seed.R > 40 ? (byte)(seed.R / 3) : (byte)28, seed.G > 40 ? (byte)(seed.G / 3) : (byte)27, seed.B > 40 ? (byte)(seed.B / 3) : (byte)31);
            var onSurface = Mix(black, seed, 0.14);
            var accent = Mix(seed, System.Windows.Media.Color.FromRgb(64, 90, 170), 0.55);
            return new MaterialPalette(surface, surfaceHigh, tileHover, outline, onSurface, accent);
        }
        else
        {
            // Distinct tonal ladder for both Obsidian black (#16171B) and Slate gray (#353840)
            double lum = (0.299 * seed.R + 0.587 * seed.G + 0.114 * seed.B) / 255.0;
            var baseDark = lum < 0.14
                ? Mix(seed, System.Windows.Media.Color.FromRgb(20, 21, 24), 0.55)
                : Mix(seed, System.Windows.Media.Color.FromRgb(28, 30, 35), 0.18);
            var surfaceHigh = Mix(baseDark, white, lum < 0.14 ? 0.085 : 0.105);
            var tileHover = Mix(baseDark, white, lum < 0.14 ? 0.205 : 0.235);
            var outline = System.Windows.Media.Color.FromArgb(88, 220, 223, 230);
            var onSurface = System.Windows.Media.Color.FromRgb(240, 242, 246);
            var accent = Mix(seed, System.Windows.Media.Color.FromRgb(168, 199, 250), 0.72);
            return new MaterialPalette(baseDark, surfaceHigh, tileHover, outline, onSurface, accent);
        }
    }
}

public class ShortcutItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string TargetPath { get; set; } = string.Empty;
    public string? Arguments { get; set; }
    public string? CustomIconPath { get; set; }
}
