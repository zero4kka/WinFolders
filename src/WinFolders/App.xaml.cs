using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using WinFolders.Installer;
using WinFolders.Models;
using WinFolders.Native;
using WinFolders.Services;
using WinFolders.Windows;

namespace WinFolders;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private System.Windows.Forms.NotifyIcon? _trayIcon;
    private GlobalHotkeyHelper? _hotkeyHelper;
    private DispatcherTimer? _saveDebounceTimer;
    private DispatcherTimer? _fullscreenCheckTimer;
    private readonly Stopwatch _liquidGlassClock = Stopwatch.StartNew();
    private double _lastLiquidGlassCaptureMs;
    private bool _isLiquidGlassLoopAttached;
    private bool _hasPendingSave;
    private bool _isOverlayMode;
    private readonly List<FolderWindow> _folderWindows = [];
    private readonly List<ExpandedFolderWindow> _expandedWindows = [];
    private readonly Dictionary<string, FolderSettingsWindow> _openSettings = [];
    private AppSettingsWindow? _appSettingsWindow;
    private UpdateWindow? _updateWindow;
    private UpdateCheckResult? _availableUpdate;

    public AppConfig Config { get; private set; } = new();
    public bool IsOverlayMode => _isOverlayMode;
    public UpdateCheckResult? AvailableUpdate => _availableUpdate;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            LogException(args.Exception);
            args.Handled = true;
        };

        // 0. Self-update swap mode: WinFoldersUpdate-x.y.z.exe --apply-update "<targetExe>" <parentPid>
        int applyIdx = Array.FindIndex(e.Args, a => a.Equals("--apply-update", StringComparison.OrdinalIgnoreCase));
        if (applyIdx >= 0 && applyIdx + 1 < e.Args.Length)
        {
            string targetExe = e.Args[applyIdx + 1];
            int parentPid = applyIdx + 2 < e.Args.Length && int.TryParse(e.Args[applyIdx + 2], out int parsedPid)
                ? parsedPid
                : 0;
            InstallEngine.ApplyUpdateAndRelaunch(targetExe, parentPid);
            Shutdown();
            return;
        }

        // 1. Uninstall mode: WinFolders.exe --uninstall
        if (e.Args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase)))
        {
            InstallEngine.RunInteractiveUninstall();
            Shutdown();
            return;
        }

        // 2. Unified single-runtime Installer mode: WinFoldersSetup*.exe or --install
        string exeName = Path.GetFileName(Environment.ProcessPath ?? string.Empty);
        bool isInstallerMode =
            e.Args.Any(a => a.Equals("--install", StringComparison.OrdinalIgnoreCase)) ||
            exeName.Contains("Setup", StringComparison.OrdinalIgnoreCase);

        if (isInstallerMode)
        {
            var installerWin = new InstallerWindow();
            MainWindow = installerWin;
            installerWin.Show();
            return;
        }

        // 3. Normal Desktop Widget mode
        //    If launched elevated (e.g. inherited from an Admin installer/updater or AtlasOS),
        //    automatically re-spawn at normal user integrity so Explorer Drag & Drop works reliably.
        bool skipDeelevate = e.Args.Any(a => a.Equals("--no-deelevate", StringComparison.OrdinalIgnoreCase));
        if (!skipDeelevate && ShellDropHelper.IsProcessElevated())
        {
            string? selfExe = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(selfExe) && File.Exists(selfExe))
            {
                string forwardedArgs = string.Join(" ", e.Args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a));
                string relaunchArgs = string.IsNullOrWhiteSpace(forwardedArgs)
                    ? "--no-deelevate"
                    : $"--no-deelevate {forwardedArgs}";

                if (ShellDropHelper.StartDeElevatedOrNormal(selfExe, relaunchArgs))
                {
                    Shutdown();
                    return;
                }
            }
        }

        _singleInstanceMutex = new Mutex(true, "WinFolders_SingleInstance_Mutex_v1", out bool isFirstInstance);
        if (!isFirstInstance)
        {
            ThemedDialog.Info(
                LocalizationService.T("WinFolders уже запущен", "WinFolders is already running"),
                LocalizationService.T(
                    "Программа уже работает в системном трее. Нажмите дважды на её иконку, чтобы открыть настройки.",
                    "The app is already running in the system tray. Double-click its icon to open settings."));
            Shutdown();
            return;
        }

        // Clean up temporary updater file if we just restarted after an auto-update
        bool justUpdated = false;
        int updatedIdx = Array.FindIndex(e.Args, a => a.Equals("--updated-from", StringComparison.OrdinalIgnoreCase));
        if (updatedIdx >= 0 && updatedIdx + 1 < e.Args.Length)
        {
            justUpdated = true;
            InstallEngine.CleanupTempUpdaterAsync(e.Args[updatedIdx + 1]);
        }

        try
        {
            string? selfPath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(selfPath) && File.Exists(selfPath + ".old"))
            {
                File.Delete(selfPath + ".old");
            }
        }
        catch { }

        _saveDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _saveDebounceTimer.Tick += (_, _) =>
        {
            _saveDebounceTimer.Stop();
            FlushConfigSave();
        };

        _fullscreenCheckTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };
        _fullscreenCheckTimer.Tick += OnFullscreenCheckTick;
        _fullscreenCheckTimer.Start();

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        Config = ConfigService.LoadOrCreate();
        if (!Config.LiquidGlassVSyncMigrated)
        {
            // One-time upgrade from legacy 25 FPS DispatcherTimer default to smooth 60 FPS VSync pacing
            if (Config.LiquidGlassFps == 25) Config.LiquidGlassFps = 60;
            Config.LiquidGlassVSyncMigrated = true;
            SaveConfig();
        }
        LocalizationService.SetLanguage(Config.Language);
        UpdateSharedLiquidGlassTimer();

        _hotkeyHelper = new GlobalHotkeyHelper(() => Dispatcher.BeginInvoke(() => SetOverlayMode(!_isOverlayMode)));
        if (Config.EnableOverlayHotkey)
        {
            if (!_hotkeyHelper.Enable())
            {
                ToastNotificationWindow.ShowToast(
                    LocalizationService.T(
                        "Ctrl+Alt+Space занято другой программой — используйте меню трея",
                        "Ctrl+Alt+Space is used by another app — use the tray menu"),
                    4000);
            }
        }

        InitializeTrayIcon();

        foreach (var folder in Config.Folders)
        {
            SpawnFolderWindow(folder);
        }

        if (justUpdated)
        {
            ToastNotificationWindow.ShowToast(
                LocalizationService.T(
                    $"WinFolders обновлён до v{UpdateCheckerService.CurrentVersion}",
                    $"WinFolders updated to v{UpdateCheckerService.CurrentVersion}"),
                3200);
        }
        else if (Config.AutoCheckUpdates)
        {
            _ = RunStartupUpdateCheckAsync();
        }
    }

    private async Task RunStartupUpdateCheckAsync()
    {
        try
        {
            await Task.Delay(5000);
            var result = await UpdateCheckerService.CheckForUpdatesAsync();
            if (!result.Success || !result.UpdateAvailable) return;

            await Dispatcher.InvokeAsync(() =>
            {
                _availableUpdate = result;
                RebuildTrayMenu();
                _appSettingsWindow?.RefreshState();

                if (_trayIcon != null)
                {
                    _trayIcon.ShowBalloonTip(
                        6000,
                        LocalizationService.T(
                            $"Доступно обновление WinFolders v{result.LatestVersion}",
                            $"WinFolders v{result.LatestVersion} is available"),
                        LocalizationService.T(
                            "Нажмите, чтобы посмотреть изменения и обновиться в один клик.",
                            "Click to view what's new and update in one click."),
                        System.Windows.Forms.ToolTipIcon.Info);
                }
            });
        }
        catch { }
    }

    public void SetAutoCheckUpdates(bool enabled)
    {
        Config.AutoCheckUpdates = enabled;
        SaveConfig();
    }

    public void OpenUpdateWindow(UpdateCheckResult update)
    {
        _availableUpdate = update;
        RebuildTrayMenu();
        _appSettingsWindow?.RefreshState();

        if (_updateWindow != null && _updateWindow.IsVisible)
        {
            _updateWindow.Activate();
            return;
        }

        _updateWindow = new UpdateWindow(this, update);
        _updateWindow.Closed += (_, _) => _updateWindow = null;
        _updateWindow.Show();
        _updateWindow.Activate();
    }

    public async Task CheckForUpdatesInteractiveAsync()
    {
        var result = await UpdateCheckerService.CheckForUpdatesAsync();
        if (!result.Success)
        {
            ToastNotificationWindow.ShowToast(LocalizationService.T(
                "Не удалось проверить обновления",
                "Could not check for updates"));
            return;
        }

        if (result.UpdateAvailable)
        {
            OpenUpdateWindow(result);
        }
        else
        {
            _availableUpdate = null;
            RebuildTrayMenu();
            _appSettingsWindow?.RefreshState();
            ToastNotificationWindow.ShowToast(LocalizationService.T(
                $"У вас последняя версия (v{UpdateCheckerService.CurrentVersion})",
                $"You are up to date (v{UpdateCheckerService.CurrentVersion})"));
        }
    }

    public void SetOverlayMode(bool elevated)
    {
        if (_isOverlayMode == elevated) return;
        _isOverlayMode = elevated;

        if (!elevated)
        {
            foreach (var ew in _expandedWindows.ToList())
            {
                ew.Close();
            }
        }

        foreach (var fw in _folderWindows)
        {
            DesktopWindowHelper.SetOverlayElevated(fw, elevated);
            if (elevated)
            {
                fw.SetLiquidGlassPaused(false);
                fw.CaptureLiquidGlassFrame();
            }
        }

        RebuildTrayMenu();

        if (elevated)
        {
            UpdateSharedLiquidGlassTimer();
            ToastNotificationWindow.ShowToast(
                LocalizationService.T("Папки поверх окон · Esc или Ctrl+Alt+Space чтобы вернуть", "Folders on top · Press Esc or Ctrl+Alt+Space to dismiss"),
                2200);
        }
    }

    public void SetOverlayHotkeyEnabled(bool enabled)
    {
        Config.EnableOverlayHotkey = enabled;
        if (enabled)
        {
            if (_hotkeyHelper != null && !_hotkeyHelper.Enable())
            {
                ToastNotificationWindow.ShowToast(
                    LocalizationService.T(
                        "Ctrl+Alt+Space занято другой программой — используйте меню трея",
                        "Ctrl+Alt+Space is used by another app — use the tray menu"),
                    4000);
            }
        }
        else
        {
            _hotkeyHelper?.Disable();
            SetOverlayMode(false);
        }
        SaveConfig();
    }

    public void SetLanguage(string languageSetting)
    {
        Config.Language = languageSetting;
        LocalizationService.SetLanguage(languageSetting);
        SaveConfig();

        foreach (var fw in _folderWindows) fw.RefreshLocalization();
        foreach (var sw in _openSettings.Values) sw.ApplyLocalization();
        _appSettingsWindow?.ApplyLocalization();
        RebuildTrayMenu();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            foreach (var fw in _folderWindows)
            {
                fw.EnsureOnVisibleMonitor();
            }
        }, DispatcherPriority.Background);
    }

    public void RegisterExpandedWindow(ExpandedFolderWindow win)
    {
        if (!_expandedWindows.Contains(win))
        {
            _expandedWindows.Add(win);
            UpdateSharedLiquidGlassTimer();
        }
    }

    public void UnregisterExpandedWindow(ExpandedFolderWindow win)
    {
        _expandedWindows.Remove(win);
        UpdateSharedLiquidGlassTimer();
    }

    private void OnCompositionTargetRendering(object? sender, EventArgs e)
    {
        bool anyActive = false;
        bool boostFullRate = _isOverlayMode || _expandedWindows.Count > 0;

        foreach (var fw in _folderWindows)
        {
            if (fw.UsesLiquidGlass)
            {
                anyActive = true;
                if (fw.IsDraggingWindow) boostFullRate = true;
            }
        }

        bool anySettingsGlass = false;
        foreach (var sw in _openSettings.Values)
        {
            if (sw.UsesLiquidGlass)
            {
                anySettingsGlass = true;
                if (sw.IsDraggingWindow) boostFullRate = true;
            }
        }

        if (!anyActive && _expandedWindows.Count == 0 && !anySettingsGlass)
        {
            DetachLiquidGlassLoop();
            return;
        }

        // Exact VSync-aligned frame pacer using high-resolution Stopwatch (eliminates 15.6ms DispatcherTimer jitter).
        // Automatically boosts to full VSync (up to 120 FPS) while dragging, in Overlay mode, or while expanded.
        int targetFps = boostFullRate
            ? Math.Max(Math.Clamp(Config.LiquidGlassFps, 15, 120), 120)
            : Math.Clamp(Config.LiquidGlassFps, 15, 120);

        double minIntervalMs = 1000.0 / targetFps;
        double nowMs = _liquidGlassClock.Elapsed.TotalMilliseconds;
        // Small 1.5ms tolerance so 60Hz VSync frames (~16.67ms) never skip every other tick
        if (nowMs - _lastLiquidGlassCaptureMs < minIntervalMs - 1.5)
        {
            return;
        }
        _lastLiquidGlassCaptureMs = nowMs;

        foreach (var fw in _folderWindows)
        {
            if (fw.UsesLiquidGlass)
            {
                fw.OnSharedLiquidGlassTick();
            }
        }

        for (int i = _expandedWindows.Count - 1; i >= 0; i--)
        {
            _expandedWindows[i].OnSharedLiquidGlassTick();
        }

        foreach (var sw in _openSettings.Values)
        {
            if (sw.UsesLiquidGlass)
            {
                sw.OnSharedLiquidGlassTick();
            }
        }
    }

    private void OnFullscreenCheckTick(object? sender, EventArgs e)
    {
        bool pauseEnabled = Config.PauseLiquidGlassInFullscreen;
        bool anyUnpaused = _expandedWindows.Count > 0 || _openSettings.Values.Any(s => s.UsesLiquidGlass);

        foreach (var fw in _folderWindows)
        {
            if (!fw.UsesLiquidGlass) continue;

            // Never freeze Liquid Glass while folders are elevated on top of other windows (Ctrl+Alt+Space)
            // or while the user is actively dragging the folder.
            bool shouldPause = !_isOverlayMode &&
                               !fw.IsDraggingWindow &&
                               pauseEnabled &&
                               FullscreenDetector.IsFullscreenActiveForWindow(fw);
            fw.SetLiquidGlassPaused(shouldPause);
            if (!shouldPause) anyUnpaused = true;
        }

        if (anyUnpaused)
            UpdateSharedLiquidGlassTimer();
        else
            DetachLiquidGlassLoop();
    }

    public void UpdateSharedLiquidGlassTimer()
    {
        bool anyEnabled = Config.Folders.Any(f => f.LiquidGlassEnabled && !f.MaterialYouStyle) ||
                          _expandedWindows.Count > 0 ||
                          _openSettings.Values.Any(s => s.UsesLiquidGlass);
        if (!anyEnabled)
        {
            DetachLiquidGlassLoop();
            return;
        }

        if (!_isLiquidGlassLoopAttached)
        {
            _lastLiquidGlassCaptureMs = 0;
            CompositionTarget.Rendering += OnCompositionTargetRendering;
            _isLiquidGlassLoopAttached = true;
        }
    }

    private void DetachLiquidGlassLoop()
    {
        if (_isLiquidGlassLoopAttached)
        {
            CompositionTarget.Rendering -= OnCompositionTargetRendering;
            _isLiquidGlassLoopAttached = false;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _hotkeyHelper?.Dispose();
        _fullscreenCheckTimer?.Stop();
        DetachLiquidGlassLoop();
        FlushConfigSave();
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        try
        {
            _singleInstanceMutex?.ReleaseMutex();
        }
        catch { }
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }

    private void SpawnFolderWindow(FolderModel folder)
    {
        var win = new FolderWindow(folder, this);
        _folderWindows.Add(win);
        win.Show();
        UpdateSharedLiquidGlassTimer();
    }

    public void CreateNewFolderNear(FolderWindow? anchor = null)
    {
        double baseLeft = anchor != null ? anchor.Left + anchor.Width + 18 : 80 + _folderWindows.Count * 40;
        double baseTop = anchor != null ? anchor.Top : 80 + _folderWindows.Count * 40;

        if (anchor != null && anchor.IsLoaded)
        {
            var dpi = VisualTreeHelper.GetDpi(anchor);
            var metrics = DesktopGridHelper.GetMetricsForPoint(anchor.Left + anchor.Width / 2.0, anchor.Top + anchor.Height / 2.0, dpi);
            if (baseLeft + anchor.Width > metrics.WorkRight)
            {
                baseLeft = metrics.OriginLeft;
                baseTop = anchor.Top + anchor.Height + 18;
            }
        }

        CreateNewFolder(baseLeft, baseTop, inheritStyleFrom: anchor?.Folder);
    }

    public void CreateNewFolder(double? left = null, double? top = null, FolderModel? inheritStyleFrom = null)
    {
        var folder = new FolderModel
        {
            Name = LocalizationService.T($"Папка {Config.Folders.Count + 1}", $"Folder {Config.Folders.Count + 1}"),
            Left = left ?? (80 + Config.Folders.Count * 40),
            Top = top ?? (80 + Config.Folders.Count * 40),
            Items = []
        };
        if (inheritStyleFrom != null)
        {
            folder.CopyStyleFrom(inheritStyleFrom);
        }

        Config.Folders.Add(folder);
        SaveConfig();
        SpawnFolderWindow(folder);
        RebuildTrayMenu();
    }

    public void CreateAiDockNear(FolderWindow? anchor = null)
    {
        double baseLeft = anchor != null ? anchor.Left : 120 + _folderWindows.Count * 30;
        double baseTop = anchor != null ? anchor.Top + anchor.Height + 18 : 120 + _folderWindows.Count * 30;

        var dock = new FolderModel
        {
            Name = LocalizationService.T("ИИ-док", "AI Dock"),
            Left = baseLeft,
            Top = baseTop,
            Columns = 5,
            Rows = 1,
            CellSize = 68,
            CellSpacing = 8,
            Padding = 10,
            CornerRadius = 44,
            BackgroundHex = "#16171B",
            BackgroundOpacity = 0.90,
            ShowRimAndBorder = true,
            LiquidGlassEnabled = true,
            MaterialYouStyle = true,
            LiquidGlassRefraction = 18.0,
            LiquidGlassBlur = 3.2,
            LiquidGlassRim = 0.65,
            ShowTileBackground = true,
            TileOpacity = 0.08,
            MonochromeIcons = true,
            ShowFolderTitle = false,
            Items =
            [
                new ShortcutItem { Name = "ChatGPT", TargetPath = "https://chatgpt.com", CustomIconPath = BuiltInIcons.MakePath("openai") },
                new ShortcutItem { Name = "Gemini", TargetPath = "https://gemini.google.com", CustomIconPath = BuiltInIcons.MakePath("gemini") },
                new ShortcutItem { Name = "Claude", TargetPath = "https://claude.ai", CustomIconPath = BuiltInIcons.MakePath("claude") },
                new ShortcutItem { Name = "Grok", TargetPath = "https://grok.com", CustomIconPath = BuiltInIcons.MakePath("grok") },
                new ShortcutItem { Name = "Perplexity", TargetPath = "https://www.perplexity.ai", CustomIconPath = BuiltInIcons.MakePath("perplexity") }
            ]
        };

        Config.Folders.Add(dock);
        SaveConfig();
        SpawnFolderWindow(dock);
        RebuildTrayMenu();
    }

    public void DeleteFolder(FolderWindow window)
    {
        if (_openSettings.TryGetValue(window.Folder.Id, out var settingsWin))
        {
            settingsWin.Close();
        }

        _folderWindows.Remove(window);
        Config.Folders.Remove(window.Folder);
        window.Close();
        UpdateSharedLiquidGlassTimer();
        SaveConfig();
        RebuildTrayMenu();
    }

    public void NotifyFolderStyleChanged(string folderId)
    {
        if (_openSettings.TryGetValue(folderId, out var sw))
        {
            sw.ReloadFromModel();
        }
        UpdateSharedLiquidGlassTimer();
    }

    public void ApplyStyleToAllFolders(FolderModel source)
    {
        int updated = 0;
        foreach (var fw in _folderWindows)
        {
            if (fw.Folder.Id == source.Id) continue;
            fw.Folder.CopyStyleFrom(source);
            fw.ApplyVisualsAndLayout();
            updated++;
        }

        foreach (var sw in _openSettings.Values)
        {
            sw.ReloadFromModel();
        }

        UpdateSharedLiquidGlassTimer();
        SaveConfig();

        ToastNotificationWindow.ShowToast(
            updated > 0
                ? LocalizationService.T($"Стиль применён ко всем папкам ({updated + 1})", $"Style applied to all folders ({updated + 1})")
                : LocalizationService.T("Других папок пока нет", "No other folders yet"));
    }

    public void RemoveItemWithUndo(FolderWindow folderWindow, ShortcutItem item, Action? afterChange = null)
    {
        var folder = folderWindow.Folder;
        int originalIndex = folder.Items.IndexOf(item);
        if (originalIndex < 0) return;

        folder.Items.RemoveAt(originalIndex);
        SaveConfig();
        folderWindow.ApplyVisualsAndLayout();
        afterChange?.Invoke();

        ToastNotificationWindow.ShowActionToast(
            LocalizationService.T($"Убрано: {item.Name}", $"Removed: {item.Name}"),
            LocalizationService.T("Вернуть", "Undo"),
            () =>
            {
                if (!Config.Folders.Contains(folder)) return;
                if (folder.Items.Any(x => x.Id == item.Id)) return;
                int insertAt = Math.Clamp(originalIndex, 0, folder.Items.Count);
                folder.Items.Insert(insertAt, item);
                SaveConfig();
                folderWindow.ApplyVisualsAndLayout();
                afterChange?.Invoke();
                foreach (var sw in _openSettings.Values)
                {
                    if (sw.FolderId == folder.Id) sw.RefreshItemsExternal();
                }
            },
            durationMs: 4500);
    }

    public void MoveItemBetweenFolders(string sourceFolderId, string itemId, FolderWindow targetWindow)
    {
        var sourceWin = _folderWindows.FirstOrDefault(w => w.Folder.Id == sourceFolderId);
        if (sourceWin == null || sourceWin == targetWindow) return;

        var item = sourceWin.Folder.Items.FirstOrDefault(i => i.Id == itemId);
        if (item == null) return;

        if (targetWindow.Folder.Items.Any(x => string.Equals(x.TargetPath, item.TargetPath, StringComparison.OrdinalIgnoreCase)))
        {
            ToastNotificationWindow.ShowToast(LocalizationService.T(
                $"«{item.Name}» уже есть в «{targetWindow.Folder.Name}»",
                $"\"{item.Name}\" is already in \"{targetWindow.Folder.Name}\""));
            return;
        }

        sourceWin.Folder.Items.Remove(item);
        targetWindow.Folder.Items.Add(item);
        SaveConfig();
        sourceWin.ApplyVisualsAndLayout();
        targetWindow.ApplyVisualsAndLayout();
        ToastNotificationWindow.ShowToast(LocalizationService.T(
            $"Перенесено в «{targetWindow.Folder.Name}»",
            $"Moved to \"{targetWindow.Folder.Name}\""));
    }

    public void ExportConfig()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = LocalizationService.T("Экспорт настроек WinFolders", "Export WinFolders settings"),
            Filter = LocalizationService.T("Конфигурация WinFolders (*.json)|*.json", "WinFolders config (*.json)|*.json"),
            FileName = $"WinFolders-backup-{DateTime.Now:yyyy-MM-dd}.json"
        };

        if (dlg.ShowDialog() == true)
        {
            try
            {
                FlushConfigSave();
                ConfigService.SaveToFile(Config, dlg.FileName);
                ToastNotificationWindow.ShowToast(LocalizationService.T("Конфигурация успешно экспортирована", "Configuration exported"));
            }
            catch (Exception ex)
            {
                ThemedDialog.Info(LocalizationService.T("Ошибка экспорта", "Export error"), ex.Message);
            }
        }
    }

    public void ImportConfig()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = LocalizationService.T("Импорт настроек WinFolders", "Import WinFolders settings"),
            Filter = LocalizationService.T("Конфигурация WinFolders (*.json)|*.json", "WinFolders config (*.json)|*.json")
        };

        if (dlg.ShowDialog() == true)
        {
            try
            {
                var loaded = ConfigService.LoadFromFile(dlg.FileName);
                if (loaded == null)
                {
                    ThemedDialog.Info(
                        LocalizationService.T("Неверный файл", "Invalid file"),
                        LocalizationService.T("Выбранный JSON-файл не содержит папок WinFolders.", "Selected JSON file does not contain WinFolders folders."));
                    return;
                }

                // Close open settings & existing folder windows, then respawn from imported config
                foreach (var sw in _openSettings.Values.ToList()) sw.Close();
                _openSettings.Clear();
                foreach (var fw in _folderWindows.ToList()) fw.Close();
                _folderWindows.Clear();

                Config = loaded;
                LocalizationService.SetLanguage(Config.Language);
                ConfigService.Save(Config);
                foreach (var folder in Config.Folders) SpawnFolderWindow(folder);
                UpdateSharedLiquidGlassTimer();
                RebuildTrayMenu();
                _appSettingsWindow?.RefreshState();
                ToastNotificationWindow.ShowToast(LocalizationService.T(
                    $"Импортировано папок: {Config.Folders.Count}",
                    $"Imported folders: {Config.Folders.Count}"));
            }
            catch (Exception ex)
            {
                ThemedDialog.Info(LocalizationService.T("Ошибка импорта", "Import error"), ex.Message);
            }
        }
    }

    public void OpenAppSettings()
    {
        if (_appSettingsWindow != null && _appSettingsWindow.IsVisible)
        {
            _appSettingsWindow.RefreshState();
            _appSettingsWindow.Activate();
            return;
        }

        _appSettingsWindow = new AppSettingsWindow(this);
        _appSettingsWindow.Closed += (_, _) => _appSettingsWindow = null;
        _appSettingsWindow.Show();
        _appSettingsWindow.Activate();
    }

    public void RefreshTrayMenu() => RebuildTrayMenu();

    public void OpenFolderSettings(FolderWindow folderWindow)
    {
        string id = folderWindow.Folder.Id;
        if (_openSettings.TryGetValue(id, out var existing) && existing.IsVisible)
        {
            existing.Activate();
            return;
        }

        var win = new FolderSettingsWindow(folderWindow, this);
        _openSettings[id] = win;
        win.Closed += (_, _) =>
        {
            _openSettings.Remove(id);
            RebuildTrayMenu();
        };
        win.Show();
        win.Activate();
    }

    public void SetLockPositions(bool locked)
    {
        Config.LockPositions = locked;
        SaveConfig();
        RebuildTrayMenu();
    }

    public void SetSnapToWindowsGrid(bool enabled)
    {
        Config.SnapToWindowsGrid = enabled;
        foreach (var fw in _folderWindows)
        {
            fw.ApplyVisualsAndLayout();
        }
        SaveConfig();
        RebuildTrayMenu();
    }

    public void SetLiquidGlassFps(int fps)
    {
        Config.LiquidGlassFps = Math.Clamp(fps, 15, 120);
        UpdateSharedLiquidGlassTimer();
        SaveConfig();
    }

    public void SetPauseLiquidGlassInFullscreen(bool enabled)
    {
        Config.PauseLiquidGlassInFullscreen = enabled;
        if (!enabled)
        {
            foreach (var fw in _folderWindows)
            {
                fw.SetLiquidGlassPaused(false);
            }
        }
        SaveConfig();
    }

    public void SaveConfig()
    {
        UpdateSharedLiquidGlassTimer();
        _hasPendingSave = true;
        if (_saveDebounceTimer != null)
        {
            _saveDebounceTimer.Stop();
            _saveDebounceTimer.Start();
        }
        else
        {
            FlushConfigSave();
        }
    }

    private void FlushConfigSave()
    {
        if (!_hasPendingSave) return;
        _hasPendingSave = false;
        try
        {
            ConfigService.Save(Config);
        }
        catch { }
    }

    private void InitializeTrayIcon()
    {
        _trayIcon = new System.Windows.Forms.NotifyIcon
        {
            Text = "WinFolders — Папки рабочего стола",
            Icon = CreateTrayIcon(),
            Visible = true
        };

        _trayIcon.DoubleClick += (_, _) => Dispatcher.BeginInvoke(OpenAppSettings);
        _trayIcon.BalloonTipClicked += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            if (_availableUpdate is { UpdateAvailable: true } upd)
            {
                OpenUpdateWindow(upd);
            }
        });
        RebuildTrayMenu();
    }

    private void RebuildTrayMenu()
    {
        if (_trayIcon == null) return;

        var menu = new System.Windows.Forms.ContextMenuStrip
        {
            Renderer = new DarkTrayMenuRenderer(),
            ShowImageMargin = true,
            ShowCheckMargin = false,
            Font = new System.Drawing.Font("Segoe UI", 9.5f)
        };

        if (_availableUpdate is { UpdateAvailable: true } pendingUpdate)
        {
            var updateItem = new System.Windows.Forms.ToolStripMenuItem(
                LocalizationService.T(
                    $"↑ Обновить до v{pendingUpdate.LatestVersion}...",
                    $"↑ Update to v{pendingUpdate.LatestVersion}..."),
                null,
                (_, _) => Dispatcher.BeginInvoke(() => OpenUpdateWindow(pendingUpdate)))
            {
                ForeColor = System.Drawing.Color.FromArgb(147, 197, 253),
                Font = new System.Drawing.Font("Segoe UI", 9.5f, System.Drawing.FontStyle.Bold)
            };
            menu.Items.Add(updateItem);
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        }

        menu.Items.Add(LocalizationService.T("Настройки WinFolders...", "WinFolders settings..."), null, (_, _) => Dispatcher.BeginInvoke(OpenAppSettings));
        menu.Items.Add(LocalizationService.T("+ Создать новую папку", "+ Create new folder"), null, (_, _) => Dispatcher.BeginInvoke(() => CreateNewFolderNear(_folderWindows.LastOrDefault())));
        menu.Items.Add(LocalizationService.T("+ ИИ-док (5×1 пилюля)", "+ AI Dock (5×1 pill)"), null, (_, _) => Dispatcher.BeginInvoke(() => CreateAiDockNear(_folderWindows.LastOrDefault())));
        var overlayItem = new System.Windows.Forms.ToolStripMenuItem(
            _isOverlayMode
                ? LocalizationService.T("Вернуть на рабочий стол (Ctrl+Alt+Space)", "Send back to desktop (Ctrl+Alt+Space)")
                : LocalizationService.T("Поверх окон (Ctrl+Alt+Space)", "Bring to front (Ctrl+Alt+Space)"))
        {
            Checked = _isOverlayMode
        };
        overlayItem.Click += (_, _) => Dispatcher.BeginInvoke(() => SetOverlayMode(!_isOverlayMode));
        menu.Items.Add(overlayItem);

        var foldersMenu = new System.Windows.Forms.ToolStripMenuItem(LocalizationService.T($"Папки ({_folderWindows.Count})", $"Folders ({_folderWindows.Count})"));
        if (_folderWindows.Count == 0)
        {
            var emptyItem = new System.Windows.Forms.ToolStripMenuItem(LocalizationService.T("(нет папок)", "(no folders)")) { Enabled = false };
            foldersMenu.DropDownItems.Add(emptyItem);
        }
        else
        {
            foreach (var fw in _folderWindows)
            {
                var captured = fw;
                foldersMenu.DropDownItems.Add(captured.Folder.Name, null, (_, _) => Dispatcher.BeginInvoke(() => OpenFolderSettings(captured)));
            }
        }
        menu.Items.Add(foldersMenu);
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());

        var snapItem = new System.Windows.Forms.ToolStripMenuItem(LocalizationService.T("Выравнивать по сетке Windows", "Snap to Windows grid"))
        {
            Checked = Config.SnapToWindowsGrid,
            CheckOnClick = true
        };
        snapItem.Click += (_, _) =>
        {
            bool next = snapItem.Checked;
            Dispatcher.BeginInvoke(() => SetSnapToWindowsGrid(next));
        };
        menu.Items.Add(snapItem);

        var lockItem = new System.Windows.Forms.ToolStripMenuItem(LocalizationService.T("Закрепить позиции папок", "Lock folder positions"))
        {
            Checked = Config.LockPositions,
            CheckOnClick = true
        };
        lockItem.Click += (_, _) =>
        {
            bool next = lockItem.Checked;
            Dispatcher.BeginInvoke(() => SetLockPositions(next));
        };
        menu.Items.Add(lockItem);

        var autostartItem = new System.Windows.Forms.ToolStripMenuItem(LocalizationService.T("Автозапуск с Windows", "Start with Windows"))
        {
            Checked = AutostartService.IsEnabled(),
            CheckOnClick = true
        };
        autostartItem.Click += (_, _) =>
        {
            bool next = autostartItem.Checked;
            Dispatcher.BeginInvoke(() => AutostartService.SetEnabled(next));
        };
        menu.Items.Add(autostartItem);

        menu.Items.Add(LocalizationService.T("Открыть папку конфигурации", "Open config folder"), null, (_, _) =>
        {
            Directory.CreateDirectory(ConfigService.ConfigDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", ConfigService.ConfigDirectory) { UseShellExecute = true });
        });

        menu.Items.Add(LocalizationService.T("Проверить обновления...", "Check for updates..."), null, (_, _) =>
        {
            Dispatcher.BeginInvoke(async () => await CheckForUpdatesInteractiveAsync());
        });

        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add(LocalizationService.T("Выход", "Exit"), null, (_, _) => Dispatcher.BeginInvoke(Shutdown));

        var old = _trayIcon.ContextMenuStrip;
        _trayIcon.ContextMenuStrip = menu;
        if (old != null)
        {
            Dispatcher.BeginInvoke(() => old.Dispose(), DispatcherPriority.Background);
        }
    }

    private static void LogException(Exception ex)
    {
        try
        {
            Directory.CreateDirectory(ConfigService.ConfigDirectory);
            string logPath = Path.Combine(ConfigService.ConfigDirectory, "error.log");
            File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
        }
        catch { }
    }

    private static Icon CreateTrayIcon()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/WinFolders;component/Assets/app.ico", UriKind.Absolute);
            var streamInfo = GetResourceStream(uri);
            if (streamInfo?.Stream != null)
            {
                using var s = streamInfo.Stream;
                return new Icon(s, 32, 32);
            }
        }
        catch { }

        string? exePath = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(exePath))
        {
            var associated = Icon.ExtractAssociatedIcon(exePath);
            if (associated != null) return associated;
        }

        return SystemIcons.Application;
    }
}
