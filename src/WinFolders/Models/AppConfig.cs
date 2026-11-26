using System.Text.Json.Serialization;
using System.Windows.Media;

namespace WinFolders.Models;

public class AppConfig
{
    public bool LockPositions { get; set; } = false;
    public bool SnapToWindowsGrid { get; set; } = true;
    public int LiquidGlassFps { get; set; } = 25;
    public bool PauseLiquidGlassInFullscreen { get; set; } = true;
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

    /// <summary>
    /// Base cell size in DIPs. Controls overall folder width & height proportionally to Columns x Rows.
    /// </summary>
    public double CellSize { get; set; } = 90;
    public double CellSpacing { get; set; } = 12;
    public double Padding { get; set; } = 16;
    public double CornerRadius { get; set; } = 28;

    /// <summary>
    /// RGB hex color for folder background (e.g. "#121216", "#1A365D", "#F5F7FA").
    /// </summary>
    public string BackgroundHex { get; set; } = "#121216";

    /// <summary>
    /// Opacity from 0.0 to 1.0 (default 0.30 = 30%).
    /// </summary>
    public double BackgroundOpacity { get; set; } = 0.30;

    public bool BlurEnabled { get; set; } = true;
    public bool LiquidGlassEnabled { get; set; } = true;
    public bool ShowTileBackground { get; set; } = true;
    public double TileOpacity { get; set; } = 0.16;
    public bool ShowFolderTitle { get; set; } = false;

    public List<ShortcutItem> Items { get; set; } = [];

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
        catch
        {
            // Fallback to dark theme
        }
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
