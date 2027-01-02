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
    public void UpdateChecker_SelectsOptimalAssetForInstallMode()
    {
        var assets = new List<UpdateAssetInfo>
        {
            new("WinFolders-Preview.html", "https://example.com/preview.html", 150_000),
            new("WinFoldersSetup.exe", "https://example.com/WinFoldersSetup.exe", 74_000_000, "sha256:aaa"),
            new("WinFoldersSetup-light.exe", "https://example.com/WinFoldersSetup-light.exe", 450_000, "sha256:bbb")
        };

        var lightChoice = UpdateCheckerService.SelectBestAsset(assets, preferSelfContained: false);
        Assert.NotNull(lightChoice);
        Assert.Equal("WinFoldersSetup-light.exe", lightChoice!.Value.Name);

        var fullChoice = UpdateCheckerService.SelectBestAsset(assets, preferSelfContained: true);
        Assert.NotNull(fullChoice);
        Assert.Equal("WinFoldersSetup.exe", fullChoice!.Value.Name);
    }

    [Fact]
    public void UpdateChecker_ParsesGitHubReleaseJsonAndCleansNotes()
    {
        const string sampleJson = """
        {
          "tag_name": "v1.4.0",
          "html_url": "https://github.com/zero4kka/WinFolders/releases/tag/v1.4.0",
          "body": "[![Demo](https://img.shields.io/badge/demo-open-blue)](https://zero4kka.github.io/WinFolders/)\n\n### Что нового\n- **Автообновление** — работает в один клик.\n- Исправлены мелкие ошибки.\n\n### Что скачать\n- WinFoldersSetup.exe\n\n<p align=\"center\">Coded with love</p>",
          "assets": [
            {
              "name": "WinFoldersSetup-light.exe",
              "browser_download_url": "https://github.com/zero4kka/WinFolders/releases/download/v1.4.0/WinFoldersSetup-light.exe",
              "size": 452000,
              "digest": "sha256:0123456789abcdef"
            },
            {
              "name": "WinFoldersSetup.exe",
              "browser_download_url": "https://github.com/zero4kka/WinFolders/releases/download/v1.4.0/WinFoldersSetup.exe",
              "size": 74000000,
              "digest": "sha256:fedcba9876543210"
            }
          ]
        }
        """;

        var result = UpdateCheckerService.ParseReleaseJson(sampleJson, "1.3.0", preferSelfContained: false);
        Assert.True(result.Success);
        Assert.True(result.UpdateAvailable);
        Assert.Equal("1.4.0", result.LatestVersion);
        Assert.NotNull(result.BestAsset);
        Assert.Equal("WinFoldersSetup-light.exe", result.BestAsset!.Value.Name);
        Assert.Equal("sha256:0123456789abcdef", result.BestAsset!.Value.Sha256Digest);
        Assert.Contains("• Автообновление — работает в один клик.", result.ReleaseNotes);
        Assert.DoesNotContain("img.shields.io", result.ReleaseNotes);
        Assert.DoesNotContain("Что скачать", result.ReleaseNotes);
        Assert.DoesNotContain("<p align=", result.ReleaseNotes);
    }

    [Fact]
    public async Task UpdateChecker_VerifiesSha256DigestAccurately()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"wf-sha-test-{Guid.NewGuid():N}.bin");
        try
        {
            await File.WriteAllTextAsync(tempFile, "WinFolders-Update-Payload");
            // SHA-256 of UTF-8 "WinFolders-Update-Payload"
            byte[] expectedBytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("WinFolders-Update-Payload"));
            string expectedHex = Convert.ToHexString(expectedBytes).ToLowerInvariant();

            Assert.True(await UpdateCheckerService.VerifySha256Async(tempFile, $"sha256:{expectedHex}"));
            Assert.False(await UpdateCheckerService.VerifySha256Async(tempFile, "sha256:0000000000000000000000000000000000000000000000000000000000000000"));
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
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

    [Fact]
    public void FolderModel_CopyStyleFromPreservesPositionAndItems()
    {
        var source = new FolderModel
        {
            Name = "Source",
            Left = 100,
            Top = 200,
            Columns = 4,
            Rows = 3,
            CellSize = 78,
            CornerRadius = 18,
            BackgroundHex = "#1A365D",
            BackgroundOpacity = 0.45,
            LiquidGlassEnabled = true,
            LiquidGlassRefraction = 32,
            LiquidGlassBlur = 5.5,
            LiquidGlassRim = 1.2,
            ShowTileBackground = false,
            ShowFolderTitle = true,
            Items = [new ShortcutItem { Name = "AppA", TargetPath = "a.exe" }]
        };

        var targetItem = new ShortcutItem { Name = "AppB", TargetPath = "b.exe" };
        var target = new FolderModel
        {
            Name = "Target",
            Left = 500,
            Top = 600,
            Items = [targetItem]
        };

        target.CopyStyleFrom(source);

        Assert.Equal("Target", target.Name);
        Assert.Equal(500, target.Left);
        Assert.Equal(600, target.Top);
        Assert.Single(target.Items);
        Assert.Equal("AppB", target.Items[0].Name);
        Assert.Equal(4, target.Columns);
        Assert.Equal(3, target.Rows);
        Assert.Equal(78, target.CellSize);
        Assert.Equal(18, target.CornerRadius);
        Assert.Equal("#1A365D", target.BackgroundHex);
        Assert.Equal(0.45, target.BackgroundOpacity);
        Assert.Equal(32, target.LiquidGlassRefraction);
        Assert.Equal(5.5, target.LiquidGlassBlur);
        Assert.Equal(1.2, target.LiquidGlassRim);
        Assert.False(target.ShowTileBackground);
        Assert.True(target.ShowFolderTitle);
    }

    [Fact]
    public void ConfigService_Preserves120FpsAndLiquidGlassTuning()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"winfolders-fps-test-{Guid.NewGuid():N}.json");
        try
        {
            var cfg = new AppConfig
            {
                LiquidGlassFps = 120,
                Folders =
                [
                    new FolderModel
                    {
                        Name = "HighFps",
                        LiquidGlassRefraction = 36,
                        LiquidGlassBlur = 4.5,
                        LiquidGlassRim = 1.1
                    }
                ]
            };

            ConfigService.SaveToFile(cfg, tempFile);
            var loaded = ConfigService.LoadFromFile(tempFile);

            Assert.NotNull(loaded);
            Assert.Equal(120, loaded!.LiquidGlassFps);
            Assert.Equal(36, loaded.Folders[0].LiquidGlassRefraction);
            Assert.Equal(4.5, loaded.Folders[0].LiquidGlassBlur);
            Assert.Equal(1.1, loaded.Folders[0].LiquidGlassRim);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void ConfigService_AllowsSingleRowPillDockAndMonochromeMode()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"winfolders-dock-test-{Guid.NewGuid():N}.json");
        try
        {
            var cfg = new AppConfig
            {
                Folders =
                [
                    new FolderModel
                    {
                        Name = "AI Dock",
                        Columns = 5,
                        Rows = 1,
                        CellSize = 68,
                        CellSpacing = 8,
                        Padding = 10,
                        CornerRadius = 44,
                        MonochromeIcons = true,
                        Items =
                        [
                            new ShortcutItem { Name = "ChatGPT", TargetPath = "https://chatgpt.com", CustomIconPath = BuiltInIcons.MakePath("openai") },
                            new ShortcutItem { Name = "Gemini", TargetPath = "https://gemini.google.com", CustomIconPath = BuiltInIcons.MakePath("gemini") }
                        ]
                    }
                ]
            };

            ConfigService.SaveToFile(cfg, tempFile);
            var loaded = ConfigService.LoadFromFile(tempFile);

            Assert.NotNull(loaded);
            var f = loaded!.Folders[0];
            Assert.Equal(5, f.Columns);
            Assert.Equal(1, f.Rows);
            Assert.Equal(44, f.CornerRadius);
            Assert.True(f.MonochromeIcons);
            Assert.Equal("https://chatgpt.com", f.Items[0].TargetPath);
            Assert.Equal("builtin:openai", f.Items[0].CustomIconPath);
            Assert.Equal("chatgpt.com", AppLauncher.GetFriendlyName("https://chatgpt.com"));
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void BuiltInIcons_RendersAllGlyphsUnderRussianCulture()
    {
        var prevCulture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("ru-RU");
            Exception? staError = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var tint = System.Windows.Media.Color.FromRgb(236, 238, 242);
                    foreach (var desc in BuiltInIcons.All)
                    {
                        var img = BuiltInIcons.Render(desc.Id, 64, tint);
                        Assert.NotNull(img);
                    }
                }
                catch (Exception ex)
                {
                    staError = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            Assert.Null(staError);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = prevCulture;
        }
    }

    [Fact]
    public void FolderModel_MaterialYouPaletteDerivesTonalColorsAndCopiesFlag()
    {
        var dark = new FolderModel { BackgroundHex = "#16171B", MaterialYouStyle = true };
        var darkPal = dark.GetMaterialPalette();
        // Elevated tiles and hover pills must strictly brighten over the dark surface container
        Assert.True(darkPal.SurfaceContainerHigh.R > darkPal.SurfaceContainer.R);
        Assert.True(darkPal.TileHover.R > darkPal.SurfaceContainerHigh.R);
        Assert.True(darkPal.OnSurface.R > 200);

        var light = new FolderModel { BackgroundHex = "#F5F7FA", MaterialYouStyle = true };
        var lightPal = light.GetMaterialPalette();
        // Elevated tiles darken softly over light surface container
        Assert.True(lightPal.SurfaceContainerHigh.R < lightPal.SurfaceContainer.R);
        Assert.True(lightPal.TileHover.R < lightPal.SurfaceContainerHigh.R);
        Assert.True(lightPal.OnSurface.R < 60);

        var target = new FolderModel { MaterialYouStyle = false };
        target.CopyStyleFrom(dark);
        Assert.True(target.MaterialYouStyle);
    }

    [Fact]
    public void BuiltInIcons_MapsExtensionsToMaterialSymbolsAndPreservesAppIcons()
    {
        Assert.Equal("description", BuiltInIcons.ResolveMaterialSymbolForTarget(@"C:\notes\todo.txt"));
        Assert.Equal("pdf", BuiltInIcons.ResolveMaterialSymbolForTarget(@"C:\docs\manual.pdf"));
        Assert.Equal("folder_zip", BuiltInIcons.ResolveMaterialSymbolForTarget(@"C:\arc\pack.7z"));
        Assert.Equal("image", BuiltInIcons.ResolveMaterialSymbolForTarget(@"C:\pics\art.png"));
        Assert.Equal("music", BuiltInIcons.ResolveMaterialSymbolForTarget(@"C:\audio\track.flac"));
        Assert.Equal("movie", BuiltInIcons.ResolveMaterialSymbolForTarget(@"C:\video\clip.mp4"));
        Assert.Equal("code", BuiltInIcons.ResolveMaterialSymbolForTarget(@"C:\src\app.cs"));
        Assert.Equal("terminal", BuiltInIcons.ResolveMaterialSymbolForTarget(@"C:\scripts\run.ps1"));
        Assert.Equal("globe", BuiltInIcons.ResolveMaterialSymbolForTarget("https://example.com"));
        Assert.Equal("gemini", BuiltInIcons.ResolveMaterialSymbolForTarget("https://gemini.google.com"));

        // Custom apps/games must keep their real icon (null = do not replace with generic file symbol)
        Assert.Null(BuiltInIcons.ResolveMaterialSymbolForTarget(@"C:\Games\Frostpunk.url"));
        Assert.Null(BuiltInIcons.ResolveMaterialSymbolForTarget(@"C:\Program Files\App\app.exe"));
        Assert.Null(BuiltInIcons.ResolveMaterialSymbolForTarget(@"C:\Users\Test\Desktop\MSI Afterburner.lnk"));
    }

    [Fact]
    public void BuiltInIcons_HarmonizeToMaterialYouTonesDownNeonGreenAndPink()
    {
        Exception? staError = null;
        var thread = new Thread(() =>
        {
            try
            {
                // 2x2 pixel test image: neon green (0,255,0) and hot pink (255,20,180)
                byte[] px =
                [
                    0, 255, 0, 255,      180, 20, 255, 255,
                    255, 160, 0, 255,    240, 240, 240, 255
                ];
                var bmp = System.Windows.Media.Imaging.BitmapSource.Create(
                    2, 2, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, px, 8);
                bmp.Freeze();

                var result = BuiltInIcons.HarmonizeToMaterialYou(bmp) as System.Windows.Media.Imaging.BitmapSource;
                Assert.NotNull(result);

                byte[] outPx = new byte[16];
                result!.CopyPixels(outPx, 8, 0);

                // Neon green pixel must remain green-dominant (sage) with much lower saturation than raw 0,255,0
                int gb = outPx[0], gg = outPx[1], gr = outPx[2];
                Assert.True(gg > gr && gg > gb, $"Expected sage green dominance, got RGB({gr},{gg},{gb})");
                Assert.True(gg - Math.Min(gr, gb) < 120, $"Expected muted pastel sage, got RGB({gr},{gg},{gb})");

                // Hot pink pixel must stay warm/rosy with muted pastel saturation
                int pb = outPx[4], pg = outPx[5], pr = outPx[6];
                Assert.True(pr > pg, $"Expected dusty rose dominance, got RGB({pr},{pg},{pb})");
                Assert.True(pr - pg < 120, $"Expected muted dusty rose, got RGB({pr},{pg},{pb})");
            }
            catch (Exception ex)
            {
                staError = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(staError);
    }
}
