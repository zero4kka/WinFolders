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
    public double LiquidGlassRefraction { get; set; } = 20.0;
    public double LiquidGlassBlur { get; set; } = 3.0;
    public double LiquidGlassRim { get; set; } = 0.85;
    public bool ShowTileBackground { get; set; } = true;
    public double TileOpacity { get; set; } = 0.16;
    public bool MonochromeIcons { get; set; } = false;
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
        LiquidGlassRefraction = source.LiquidGlassRefraction;
        LiquidGlassBlur = source.LiquidGlassBlur;
        LiquidGlassRim = source.LiquidGlassRim;
        ShowTileBackground = source.ShowTileBackground;
        TileOpacity = source.TileOpacity;
        MonochromeIcons = source.MonochromeIcons;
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

    public bool IsLightTheme()
    {
        var c = ParseBackgroundColor();
        double luminance = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
        return luminance > 0.62;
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
