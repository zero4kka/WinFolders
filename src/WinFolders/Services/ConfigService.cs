using System.IO;
using System.Text.Json;
using WinFolders.Models;
using WinFolders.Native;

namespace WinFolders.Services;

public static class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string ConfigDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinFolders");

    public static string ConfigFilePath => Path.Combine(ConfigDirectory, "config.json");

    public static AppConfig LoadOrCreate()
    {
        try
        {
            if (File.Exists(ConfigFilePath))
            {
                string json = File.ReadAllText(ConfigFilePath);
                var cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                if (cfg != null && cfg.Folders.Count > 0)
                {
                    if (Sanitize(cfg))
                    {
                        Save(cfg);
                    }
                    return cfg;
                }
            }
        }
        catch
        {
            // Fall through to default creation
        }

        var defaultConfig = CreateInitialConfig();
        Save(defaultConfig);
        return defaultConfig;
    }

    public static AppConfig? LoadFromFile(string filePath)
    {
        string json = File.ReadAllText(filePath);
        var cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
        if (cfg != null && cfg.Folders.Count > 0)
        {
            Sanitize(cfg);
            return cfg;
        }
        return null;
    }

    public static void SaveToFile(AppConfig config, string filePath)
    {
        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(filePath, json);
    }

    public static void Save(AppConfig config)
    {
        Directory.CreateDirectory(ConfigDirectory);
        string tempPath = ConfigFilePath + ".tmp";
        string json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, ConfigFilePath, overwrite: true);
    }

    private static bool Sanitize(AppConfig cfg)
    {
        bool migrated = false;
        cfg.LiquidGlassFps = Math.Clamp(cfg.LiquidGlassFps <= 0 ? 60 : cfg.LiquidGlassFps, 15, 120);
        foreach (var f in cfg.Folders)
        {
            f.Columns = Math.Clamp(f.Columns, 1, 8);
            f.Rows = Math.Clamp(f.Rows, 1, 8);
            f.CellSize = Math.Clamp(f.CellSize, 48, 140);
            f.CellSpacing = Math.Clamp(f.CellSpacing, 2, 24);
            f.Padding = Math.Clamp(f.Padding, 4, 32);
            f.CornerRadius = Math.Clamp(f.CornerRadius, 0, 80);
            f.BackgroundOpacity = Math.Clamp(f.BackgroundOpacity, 0.0, 1.0);
            f.LiquidGlassRefraction = Math.Clamp(double.IsNaN(f.LiquidGlassRefraction) ? 20.0 : f.LiquidGlassRefraction, 0.0, 45.0);
            f.LiquidGlassBlur = Math.Clamp(double.IsNaN(f.LiquidGlassBlur) || f.LiquidGlassBlur <= 0 ? 3.0 : f.LiquidGlassBlur, 0.5, 8.0);
            f.LiquidGlassRim = Math.Clamp(double.IsNaN(f.LiquidGlassRim) ? 0.85 : f.LiquidGlassRim, 0.0, 1.5);
            f.TileOpacity = Math.Clamp(f.TileOpacity, 0.0, 0.9);
            f.Items ??= [];
            foreach (var item in f.Items)
            {
                string normalized = AppLauncher.NormalizeTargetPath(item.TargetPath);
                if (!string.Equals(normalized, item.TargetPath, StringComparison.Ordinal))
                {
                    item.TargetPath = normalized;
                    if (string.IsNullOrWhiteSpace(item.Name) || item.Name.Contains('.'))
                    {
                        item.Name = AppLauncher.GetFriendlyName(normalized);
                    }
                    migrated = true;
                }
            }
        }
        return migrated;
    }

    private static AppConfig CreateInitialConfig()
    {
        var folder = new FolderModel
        {
            Name = "Папка 1",
            Left = 80,
            Top = 80,
            Columns = 2,
            Rows = 2,
            CellSize = 90,
            CellSpacing = 12,
            Padding = 16,
            CornerRadius = 28,
            BackgroundHex = "#121216",
            BackgroundOpacity = 0.30,
            ShowRimAndBorder = true,
            LiquidGlassEnabled = true,
            ShowTileBackground = true,
            TileOpacity = 0.16,
            ShowFolderTitle = false,
            Items = []
        };

        return new AppConfig
        {
            LockPositions = false,
            SnapToWindowsGrid = true,
            Folders = [folder]
        };
    }
}
