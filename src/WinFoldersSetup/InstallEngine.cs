using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace WinFoldersSetup;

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

public static class InstallEngine
{
    private const string PayloadResourceName = "WinFoldersSetup.Payload.payload.zip";
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\WinFolders";
    private const string AppValueName = "WinFolders";

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, int fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
        void Resolve(IntPtr hwnd, int fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    public static async Task<string> InstallAsync(InstallOptions options, IProgress<(int Percent, string Status)> progress)
    {
        string targetDir = options.InstallDirectory.Trim().TrimEnd('\\', '/');
        string exePath = Path.Combine(targetDir, "WinFolders.exe");

        // 1. Stop running WinFolders instances cleanly
        progress.Report((10, "Остановка запущенных экземпляров WinFolders..."));
        await Task.Run(() =>
        {
            foreach (var proc in Process.GetProcessesByName("WinFolders"))
            {
                try
                {
                    proc.Kill(entireProcessTree: true);
                    proc.WaitForExit(2000);
                }
                catch { }
            }
        });
        await Task.Delay(220);

        // 2. Create directory & extract embedded payload.zip
        progress.Report((24, "Подготовка папки установки..."));
        Directory.CreateDirectory(targetDir);
        await Task.Delay(180);

        progress.Report((42, "Распаковка файлов приложения..."));
        long totalBytes = 0;
        await Task.Run(() =>
        {
            using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(PayloadResourceName);
            if (stream == null)
                throw new InvalidOperationException("Встроенный архив WinFolders не найден в установщике.");

            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            int count = Math.Max(1, archive.Entries.Count);
            int index = 0;

            foreach (var entry in archive.Entries)
            {
                string destPath = Path.Combine(targetDir, entry.FullName);
                string? destFolder = Path.GetDirectoryName(destPath);
                if (!string.IsNullOrEmpty(destFolder))
                    Directory.CreateDirectory(destFolder);

                if (!string.IsNullOrEmpty(entry.Name))
                {
                    entry.ExtractToFile(destPath, overwrite: true);
                    totalBytes += entry.Length;
                }

                index++;
                int pct = 42 + (int)Math.Round((index / (double)count) * 26);
                progress.Report((pct, $"Копирование: {entry.Name}"));
            }
        });
        await Task.Delay(160);

        // 3. Copy self as Uninstall.exe
        progress.Report((74, "Создание деинсталлятора..."));
        string uninstallExe = Path.Combine(targetDir, "Uninstall.exe");
        string? selfExe = Process.GetCurrentProcess().MainModule?.FileName;
        if (!string.IsNullOrWhiteSpace(selfExe) && File.Exists(selfExe) &&
            !string.Equals(Path.GetFullPath(selfExe), Path.GetFullPath(uninstallExe), StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(selfExe, uninstallExe, overwrite: true);
            totalBytes += new FileInfo(uninstallExe).Length;
        }
        await Task.Delay(160);

        // 4. Register in Windows Installed Apps (HKCU Uninstall)
        progress.Report((82, "Регистрация в системе Windows..."));
        RegisterUninstallEntry(targetDir, exePath, uninstallExe, (int)Math.Max(1, totalBytes / 1024));
        await Task.Delay(160);

        // 5. Autostart + Shortcuts
        progress.Report((90, "Настройка автозапуска и ярлыков..."));
        SetAutostart(options.AutostartWithWindows, exePath);

        string startMenuLnk = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            "WinFolders.lnk");
        if (options.CreateStartMenuShortcut)
            CreateShortcut(startMenuLnk, exePath, "WinFolders — папки рабочего стола Windows");
        else if (File.Exists(startMenuLnk))
            File.Delete(startMenuLnk);

        string desktopLnk = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            "WinFolders.lnk");
        if (options.CreateDesktopShortcut)
            CreateShortcut(desktopLnk, exePath, "WinFolders — папки рабочего стола Windows");

        await Task.Delay(160);

        // 6. Apply initial user preferences into %AppData%\WinFolders\config.json
        progress.Report((96, "Сохранение параметров..."));
        ApplyInitialPreferences(options);
        await Task.Delay(220);

        progress.Report((100, "Установка успешно завершена!"));
        return exePath;
    }

    public static void Uninstall()
    {
        foreach (var proc in Process.GetProcessesByName("WinFolders"))
        {
            try
            {
                proc.Kill(entireProcessTree: true);
                proc.WaitForExit(2000);
            }
            catch { }
        }

        // Remove autostart
        SetAutostart(false, string.Empty);

        // Remove shortcuts
        string startMenuLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "WinFolders.lnk");
        string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "WinFolders.lnk");
        try { if (File.Exists(startMenuLnk)) File.Delete(startMenuLnk); } catch { }
        try { if (File.Exists(desktopLnk)) File.Delete(desktopLnk); } catch { }

        // Read install location and remove Uninstall key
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
            string? selfExe = Process.GetCurrentProcess().MainModule?.FileName;
            installDir = Path.GetDirectoryName(selfExe);
        }

        // Schedule silent removal of the installation folder right after Uninstall.exe exits
        if (!string.IsNullOrWhiteSpace(installDir) && Directory.Exists(installDir))
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c timeout /t 2 /nobreak > nul & rmdir /s /q \"{installDir}\"",
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
            }
            catch { }
        }
    }

    private static void RegisterUninstallEntry(string installDir, string exePath, string uninstallExe, int sizeKb)
    {
        using var key = Registry.CurrentUser.CreateSubKey(UninstallKeyPath);
        key.SetValue("DisplayName", "WinFolders");
        key.SetValue("DisplayVersion", "1.0.0");
        key.SetValue("Publisher", "WinFolders");
        key.SetValue("InstallLocation", installDir);
        key.SetValue("DisplayIcon", exePath);
        key.SetValue("UninstallString", $"\"{uninstallExe}\" --uninstall");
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

    private static void CreateShortcut(string shortcutPath, string targetExe, string description)
    {
        var link = (IShellLinkW)new ShellLink();
        try
        {
            link.SetPath(targetExe);
            string? workDir = Path.GetDirectoryName(targetExe);
            if (!string.IsNullOrEmpty(workDir)) link.SetWorkingDirectory(workDir);
            link.SetDescription(description);
            link.SetIconLocation(targetExe, 0);

            var file = (IPersistFile)link;
            file.Save(shortcutPath, false);
        }
        finally
        {
            Marshal.ReleaseComObject(link);
        }
    }

    private static void ApplyInitialPreferences(InstallOptions options)
    {
        try
        {
            string cfgDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinFolders");
            string cfgPath = Path.Combine(cfgDir, "config.json");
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
                    ["LiquidGlassFps"] = 25,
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
                            ["BlurEnabled"] = true,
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
