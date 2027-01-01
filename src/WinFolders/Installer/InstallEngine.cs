using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using WinFolders.Services;
using WinFolders.Windows;

namespace WinFolders.Installer;

public sealed class InstallOptions
{
    public string InstallDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs",
        "WinFolders");

    public bool AutostartWithWindows { get; set; } = true;
    public bool CreateStartMenuShortcut { get; set; } = true;
    public bool CreateDesktopShortcut { get; set; } = false;
    public bool SnapToWindowsGrid { get; set; } = true;
    public bool EnableLiquidGlass { get; set; } = true;
}

/// <summary>
/// Unified single-runtime installer & uninstaller engine.
/// Copies the running executable directly as WinFolders.exe so the .NET runtime is never duplicated,
/// cutting standalone installer size in half (~71 MB instead of 136 MB) and SSD footprint by 3x.
/// </summary>
public static class InstallEngine
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\WinFolders";
    private const string AppValueName = "WinFolders";

    public static long GetRequiredBytes()
    {
        try
        {
            string? selfExe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(selfExe) && File.Exists(selfExe))
            {
                return new FileInfo(selfExe).Length;
            }
        }
        catch { }
        return 2 * 1024 * 1024;
    }

    public static string FormatRequiredSize()
    {
        double mb = GetRequiredBytes() / (1024.0 * 1024.0);
        return mb < 2.0 ? "< 2 МБ" : $"~{mb:F0} МБ";
    }

    public static async Task<string> InstallAsync(InstallOptions options, IProgress<(int Percent, string Status)> progress)
    {
        string targetDir = options.InstallDirectory.Trim().TrimEnd('\\', '/');
        string exePath = Path.Combine(targetDir, "WinFolders.exe");
        string? selfExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(selfExe) || !File.Exists(selfExe))
            throw new InvalidOperationException("Не удалось определить путь к файлу установщика.");

        // 1. Stop any running WinFolders instances (excluding our own setup PID)
        progress.Report((12, "Остановка запущенных экземпляров WinFolders..."));
        int myPid = Environment.ProcessId;
        await Task.Run(() =>
        {
            foreach (var proc in Process.GetProcessesByName("WinFolders"))
            {
                if (proc.Id == myPid) continue;
                try
                {
                    proc.Kill(entireProcessTree: true);
                    proc.WaitForExit(2000);
                }
                catch { }
            }
        });
        await Task.Delay(200);

        // 2. Create destination folder & copy binary directly
        progress.Report((30, "Подготовка папки установки..."));
        Directory.CreateDirectory(targetDir);
        await Task.Delay(160);

        progress.Report((55, "Копирование WinFolders.exe..."));
        long installedBytes = 0;
        await Task.Run(() =>
        {
            if (!string.Equals(Path.GetFullPath(selfExe), Path.GetFullPath(exePath), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(selfExe, exePath, overwrite: true);
            }
            installedBytes = new FileInfo(exePath).Length;
        });
        await Task.Delay(180);

        // 3. Register in Windows Installed Apps (uses WinFolders.exe --uninstall, zero extra copy needed!)
        progress.Report((76, "Регистрация в системе Windows..."));
        RegisterUninstallEntry(targetDir, exePath, (int)Math.Max(1, installedBytes / 1024));
        await Task.Delay(160);

        // 4. Autostart + Start Menu / Desktop shortcuts
        progress.Report((88, "Настройка автозапуска и ярлыков..."));
        SetAutostart(options.AutostartWithWindows, exePath);

        string startMenuLnk = ShortcutCreatorService.StartMenuShortcutPath;
        if (options.CreateStartMenuShortcut)
            ShortcutCreatorService.CreateShortcutAt(startMenuLnk, exePath);
        else if (File.Exists(startMenuLnk))
            File.Delete(startMenuLnk);

        string desktopLnk = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            "WinFolders.lnk");
        if (options.CreateDesktopShortcut)
            ShortcutCreatorService.CreateShortcutAt(desktopLnk, exePath);
        await Task.Delay(150);

        // 5. Apply initial preferences to %AppData%\WinFolders\config.json
        progress.Report((96, "Сохранение параметров..."));
        ApplyInitialPreferences(options);
        await Task.Delay(200);

        progress.Report((100, "Установка успешно завершена!"));
        return exePath;
    }

    public static void RunInteractiveUninstall()
    {
        bool confirmed = ThemedDialog.Confirm(
            "Удалить WinFolders?",
            "Приложение будет удалено из системы, автозапуска и меню «Пуск». Ваши настройки папок в AppData сохранятся.",
            "Удалить",
            "Отмена",
            danger: true);

        if (!confirmed) return;

        Uninstall();
        ThemedDialog.Info("Удаление завершено", "WinFolders успешно удалён с этого компьютера.", "Готово");
    }

    public static void Uninstall()
    {
        int myPid = Environment.ProcessId;
        foreach (var proc in Process.GetProcessesByName("WinFolders"))
        {
            if (proc.Id == myPid) continue;
            try
            {
                proc.Kill(entireProcessTree: true);
                proc.WaitForExit(2000);
            }
            catch { }
        }

        SetAutostart(false, string.Empty);

        string startMenuLnk = ShortcutCreatorService.StartMenuShortcutPath;
        string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "WinFolders.lnk");
        try { if (File.Exists(startMenuLnk)) File.Delete(startMenuLnk); } catch { }
        try { if (File.Exists(desktopLnk)) File.Delete(desktopLnk); } catch { }

        string? installDir = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(UninstallKeyPath, false);
            installDir = key?.GetValue("InstallLocation") as string;
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKeyPath, throwOnMissingSubKey: false);
        }
        catch { }

        if (string.IsNullOrWhiteSpace(installDir))
        {
            installDir = Path.GetDirectoryName(Environment.ProcessPath);
        }

        if (!string.IsNullOrWhiteSpace(installDir) && Directory.Exists(installDir))
        {
            try
            {
                bool needsElevation = !CanWriteToDirectory(installDir);
                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c timeout /t 2 /nobreak > nul & rmdir /s /q \"{installDir}\"",
                    CreateNoWindow = !needsElevation,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    UseShellExecute = needsElevation
                };
                if (needsElevation) psi.Verb = "runas";
                Process.Start(psi);
            }
            catch { }
        }
    }

    public static bool CanWriteToDirectory(string dir)
    {
        try
        {
            string probe = Path.Combine(dir, $".wf_probe_{Guid.NewGuid():N}");
            using (File.Create(probe)) { }
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Launches the freshly downloaded executable in --apply-update mode (auto-elevating via UAC
    /// if the current installation resides in a protected directory like Program Files).
    /// </summary>
    public static bool LaunchDownloadedUpdater(string downloadedExePath)
    {
        string? currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe) || !File.Exists(downloadedExePath))
        {
            return false;
        }

        string targetDir = Path.GetDirectoryName(currentExe) ?? string.Empty;
        bool needsElevation = !string.IsNullOrEmpty(targetDir) && !CanWriteToDirectory(targetDir);

        var psi = new ProcessStartInfo
        {
            FileName = downloadedExePath,
            Arguments = $"--apply-update \"{currentExe}\" {Environment.ProcessId}",
            UseShellExecute = true
        };
        if (needsElevation)
        {
            psi.Verb = "runas";
        }

        try
        {
            Process.Start(psi);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Executed by the newly downloaded binary when invoked with:
    ///   WinFoldersUpdate-x.y.z.exe --apply-update "&lt;targetExePath&gt;" &lt;parentPid&gt;
    /// Atomically replaces the installed binary with rollback protection, updates registry version,
    /// and relaunches the updated WinFolders.exe.
    /// </summary>
    public static void ApplyUpdateAndRelaunch(string targetExePath, int parentPid)
    {
        string? selfExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(selfExe) || string.IsNullOrWhiteSpace(targetExePath))
        {
            return;
        }

        // 1. Wait for parent WinFolders instance to exit cleanly so the exe file lock is released
        if (parentPid > 0 && parentPid != Environment.ProcessId)
        {
            try
            {
                using var parent = Process.GetProcessById(parentPid);
                if (!parent.WaitForExit(6000))
                {
                    try { parent.Kill(entireProcessTree: true); parent.WaitForExit(2000); } catch { }
                }
            }
            catch { }
        }

        // Ensure no other WinFolders process still holds the target binary
        int myPid = Environment.ProcessId;
        foreach (var proc in Process.GetProcessesByName("WinFolders"))
        {
            if (proc.Id == myPid) continue;
            try
            {
                if (!proc.WaitForExit(1500))
                {
                    proc.Kill(entireProcessTree: true);
                    proc.WaitForExit(2000);
                }
            }
            catch { }
        }

        // 2. Atomic swap with rollback safety (.old backup)
        string targetFull = Path.GetFullPath(targetExePath);
        string targetDir = Path.GetDirectoryName(targetFull) ?? string.Empty;
        string backupPath = targetFull + ".old";

        if (!string.IsNullOrEmpty(targetDir))
        {
            Directory.CreateDirectory(targetDir);
        }

        bool swapped = false;
        Exception? lastError = null;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            try
            {
                if (File.Exists(backupPath))
                {
                    try { File.Delete(backupPath); } catch { }
                }

                if (File.Exists(targetFull))
                {
                    File.Move(targetFull, backupPath, overwrite: true);
                }

                File.Copy(selfExe, targetFull, overwrite: true);
                swapped = true;

                try { if (File.Exists(backupPath)) File.Delete(backupPath); } catch { }
                break;
            }
            catch (Exception ex)
            {
                lastError = ex;
                // Restore backup if target was moved away before copy succeeded
                try
                {
                    if (!File.Exists(targetFull) && File.Exists(backupPath))
                    {
                        File.Move(backupPath, targetFull, overwrite: true);
                    }
                }
                catch { }
                Thread.Sleep(350);
            }
        }

        if (!swapped)
        {
            ThemedDialog.Info(
                LocalizationService.T("Ошибка обновления", "Update failed"),
                LocalizationService.T(
                    $"Не удалось заменить файл приложения:\n{lastError?.Message}",
                    $"Could not replace the application file:\n{lastError?.Message}"));
            return;
        }

        // 3. Keep Windows Installed Apps version & size in sync when registered
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(UninstallKeyPath, writable: true);
            if (key != null)
            {
                long sizeKb = Math.Max(1, new FileInfo(targetFull).Length / 1024);
                key.SetValue("DisplayVersion", UpdateCheckerService.CurrentVersion);
                key.SetValue("EstimatedSize", (int)sizeKb, RegistryValueKind.DWord);
            }
        }
        catch { }

        // 4. Relaunch the newly updated WinFolders.exe DE-ELEVATED (Medium IL) so Explorer Drag & Drop
        //    is never blocked by UIPI even when the updater had to elevate for Program Files.
        try
        {
            WinFolders.Native.ShellDropHelper.StartDeElevatedOrNormal(
                targetFull,
                $"--updated-from \"{selfExe}\"",
                targetDir);
        }
        catch { }
    }

    public static void CleanupTempUpdaterAsync(string tempExePath)
    {
        _ = Task.Run(async () =>
        {
            for (int i = 0; i < 10; i++)
            {
                await Task.Delay(600);
                try
                {
                    if (File.Exists(tempExePath))
                    {
                        File.Delete(tempExePath);
                    }

                    string? dir = Path.GetDirectoryName(tempExePath);
                    if (!string.IsNullOrEmpty(dir) &&
                        dir.EndsWith("WinFolders-Update", StringComparison.OrdinalIgnoreCase) &&
                        Directory.Exists(dir) &&
                        !Directory.EnumerateFileSystemEntries(dir).Any())
                    {
                        Directory.Delete(dir);
                    }
                    break;
                }
                catch { }
            }
        });
    }

    private static void RegisterUninstallEntry(string installDir, string exePath, int sizeKb)
    {
        using var key = Registry.CurrentUser.CreateSubKey(UninstallKeyPath);
        key.SetValue("DisplayName", "WinFolders");
        key.SetValue("DisplayVersion", UpdateCheckerService.CurrentVersion);
        key.SetValue("Publisher", "WinFolders");
        key.SetValue("InstallLocation", installDir);
        key.SetValue("DisplayIcon", exePath);
        key.SetValue("UninstallString", $"\"{exePath}\" --uninstall");
        key.SetValue("EstimatedSize", sizeKb, RegistryValueKind.DWord);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    private static void SetAutostart(bool enabled, string exePath)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (enabled && !string.IsNullOrWhiteSpace(exePath))
                key.SetValue(AppValueName, $"\"{exePath}\"");
            else
                key.DeleteValue(AppValueName, throwOnMissingValue: false);
        }
        catch { }
    }

    private static void ApplyInitialPreferences(InstallOptions options)
    {
        try
        {
            string cfgDir = ConfigService.ConfigDirectory;
            string cfgPath = ConfigService.ConfigFilePath;
            Directory.CreateDirectory(cfgDir);

            JsonObject root;
            if (File.Exists(cfgPath))
            {
                root = JsonNode.Parse(File.ReadAllText(cfgPath)) as JsonObject ?? new JsonObject();
            }
            else
            {
                root = new JsonObject
                {
                    ["LockPositions"] = false,
                    ["LiquidGlassFps"] = 60,
                    ["LiquidGlassVSyncMigrated"] = true,
                    ["PauseLiquidGlassInFullscreen"] = true,
                    ["Folders"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["Id"] = Guid.NewGuid().ToString("N"),
                            ["Name"] = "Папка 1",
                            ["Left"] = 80,
                            ["Top"] = 80,
                            ["Columns"] = 2,
                            ["Rows"] = 2,
                            ["CellSize"] = 90,
                            ["CellSpacing"] = 12,
                            ["Padding"] = 16,
                            ["CornerRadius"] = 28,
                            ["BackgroundHex"] = "#121216",
                            ["BackgroundOpacity"] = 0.30,
                            ["ShowRimAndBorder"] = true,
                            ["LiquidGlassEnabled"] = options.EnableLiquidGlass,
                            ["ShowTileBackground"] = true,
                            ["TileOpacity"] = 0.16,
                            ["ShowFolderTitle"] = false,
                            ["Items"] = new JsonArray()
                        }
                    }
                };
            }

            root["SnapToWindowsGrid"] = options.SnapToWindowsGrid;
            if (root["Folders"] is JsonArray folders)
            {
                foreach (var node in folders)
                {
                    if (node is JsonObject f)
                    {
                        f["LiquidGlassEnabled"] = options.EnableLiquidGlass;
                    }
                }
            }

            File.WriteAllText(cfgPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
