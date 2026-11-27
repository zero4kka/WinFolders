using System.IO;
using System.Text.Json;
using WinFolders.Models;
using WinFolders.Native;
using WinFolders.Services;
using Xunit;

namespace WinFolders.Tests;

public class CoreLogicTests
{
    [Fact]
    public void NormalizeTargetPath_PreservesShellPrefix()
    {
        string input = @"shell:AppsFolder\com.squirrel.Discord.Discord";
        Assert.Equal(input, AppLauncher.NormalizeTargetPath(input));
    }

    [Fact]
    public void NormalizeTargetPath_ConvertsBareAumidsToAppsFolder()
    {
        Assert.Equal(
            @"shell:AppsFolder\com.squirrel.Discord.Discord",
            AppLauncher.NormalizeTargetPath("com.squirrel.Discord.Discord"));

        Assert.Equal(
            @"shell:AppsFolder\Mozilla.Firefox_n80bbvh6b1yt2!App",
            AppLauncher.NormalizeTargetPath("Mozilla.Firefox_n80bbvh6b1yt2!App"));
    }

    [Fact]
    public void NormalizeTargetPath_ResolvesKnownFolderGuidOrFallsBackToAppsFolder()
    {
        // FOLDERID_System = {1AC14E77-02E7-4E5D-B744-2EB1AE5198B7} -> C:\Windows\System32
        string result = AppLauncher.NormalizeTargetPath(@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\notepad.exe");
        Assert.True(
            result.EndsWith(@"\notepad.exe", StringComparison.OrdinalIgnoreCase) &&
            File.Exists(result),
            $"Expected resolved path to notepad.exe, got: {result}");
    }

    [Fact]
    public void FolderModel_MigratesLegacyBlurEnabledFieldAndOmitsOnResave()
    {
        const string legacyJson = """
        {
          "Name": "Legacy",
          "BlurEnabled": false,
          "BackgroundHex": "#F5F7FA"
        }
        """;

        var model = JsonSerializer.Deserialize<FolderModel>(legacyJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(model);
        Assert.False(model!.ShowRimAndBorder);
        Assert.True(model.IsLightTheme());

        string reserialized = JsonSerializer.Serialize(model);
        Assert.Contains("\"ShowRimAndBorder\":false", reserialized);
        Assert.DoesNotContain("\"BlurEnabled\"", reserialized);
    }

    [Fact]
    public void DesktopGridHelper_SnapsAndClampsWithinWorkingArea()
    {
        var metrics = new DesktopGridMetrics(
            OriginLeft: 2,
            OriginTop: 2,
            WorkRight: 1920,
            WorkBottom: 1040,
            CellWidth: 80,
            CellHeight: 100);

        var (left, top) = DesktopGridHelper.SnapPositionToGrid(88, 112, 220, 220, metrics);
        Assert.Equal(86, left);  // 2 + 1 * 80 + 4 (half inset)
        Assert.Equal(106, top);  // 2 + 1 * 100 + 4

        // Off-screen negative coordinates clamp cleanly into col 0, row 0
        var (clampedLeft, clampedTop) = DesktopGridHelper.SnapPositionToGrid(-500, -300, 220, 220, metrics);
        Assert.Equal(6, clampedLeft);
        Assert.Equal(6, clampedTop);
    }

    [Fact]
    public void ConfigService_RoundTripExportAndImport()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"winfolders-test-{Guid.NewGuid():N}.json");
        try
        {
            var cfg = new AppConfig
            {
                LockPositions = true,
                SnapToWindowsGrid = false,
                LiquidGlassFps = 45,
                PauseLiquidGlassInFullscreen = true,
                Folders =
                [
                    new FolderModel
                    {
                        Name = "Test",
                        Columns = 3,
                        Rows = 3,
                        ShowRimAndBorder = false,
                        Items = [new ShortcutItem { Name = "Discord", TargetPath = "com.squirrel.Discord.Discord" }]
                    }
                ]
            };

            ConfigService.SaveToFile(cfg, tempFile);
            var loaded = ConfigService.LoadFromFile(tempFile);

            Assert.NotNull(loaded);
            Assert.True(loaded!.LockPositions);
            Assert.False(loaded.SnapToWindowsGrid);
            Assert.Equal(45, loaded.LiquidGlassFps);
            Assert.Single(loaded.Folders);
            Assert.False(loaded.Folders[0].ShowRimAndBorder);
            Assert.Equal(@"shell:AppsFolder\com.squirrel.Discord.Discord", loaded.Folders[0].Items[0].TargetPath);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void UpdateChecker_ComparesSemanticVersionsAccurately()
    {
        Assert.True(UpdateCheckerService.IsNewerVersion("1.2.0", "v1.2.1"));
        Assert.True(UpdateCheckerService.IsNewerVersion("1.2.0", "v2.0.0-beta"));
        Assert.False(UpdateCheckerService.IsNewerVersion("1.2.0", "v1.2.0"));
        Assert.False(UpdateCheckerService.IsNewerVersion("1.2.0", "v1.1.9"));
    }

    [Fact]
    public void LocalizationService_SwitchesRuAndEnCleanly()
    {
        LocalizationService.SetLanguage("ru");
        Assert.True(LocalizationService.IsRussian);
        Assert.Equal("Папка", LocalizationService.T("Папка", "Folder"));

        LocalizationService.SetLanguage("en");
        Assert.False(LocalizationService.IsRussian);
        Assert.Equal("Folder", LocalizationService.T("Папка", "Folder"));
    }
}
