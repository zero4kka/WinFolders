using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using WinFolders.Models;
using WinFolders.Native;
using WinFolders.Services;
using WinFolders.Windows;

namespace WinFolders;

public partial class App : System.Windows.Application
{

    private Mutex? _singleInstanceMutex;
    private System.Windows.Forms.NotifyIcon? _trayIcon;
    private DispatcherTimer? _saveDebounceTimer;
    private DispatcherTimer? _fullscreenCheckTimer;
    private bool _hasPendingSave;
    private readonly List<FolderWindow> _folderWindows = [];
    private readonly Dictionary<string, FolderSettingsWindow> _openSettings = [];
    private AppSettingsWindow? _appSettingsWindow;

    public AppConfig Config { get; private set; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            LogException(args.Exception);
            args.Handled = true;
        };

        _singleInstanceMutex = new Mutex(true, "WinFolders_SingleInstance_Mutex_v1", out bool isFirstInstance);
        if (!isFirstInstance)
        {
            System.Windows.MessageBox.Show(
                "WinFolders уже запущен в системном трее.",
                "WinFolders",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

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

        Config = ConfigService.LoadOrCreate();

        InitializeTrayIcon();

        foreach (var folder in Config.Folders)
        {
            SpawnFolderWindow(folder);
        }
    }

    private void OnFullscreenCheckTick(object? sender, EventArgs e)
    {
        bool pauseEnabled = Config.PauseLiquidGlassInFullscreen;
        foreach (var fw in _folderWindows)
        {
            if (!fw.Folder.LiquidGlassEnabled)
                continue;

            bool shouldPause = pauseEnabled && FullscreenDetector.IsFullscreenActiveForWindow(fw);
            fw.SetLiquidGlassPaused(shouldPause);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _fullscreenCheckTimer?.Stop();
        FlushConfigSave();
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }

    private void SpawnFolderWindow(FolderModel folder)
    {
        var win = new FolderWindow(folder, this);
        _folderWindows.Add(win);
        win.Show();
    }

    /// <summary>
    /// Creates a new folder placed cleanly next to the source folder (or in the next non-overlapping slot).
    /// </summary>
    public void CreateNewFolderNear(FolderWindow? anchor = null)
    {
        double baseLeft = anchor != null ? anchor.Left + anchor.Width + 18 : 80 + _folderWindows.Count * 40;
        double baseTop = anchor != null ? anchor.Top : 80 + _folderWindows.Count * 40;

        // If the target position runs off the right edge of the monitor, wrap to the next row below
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
            Name = $"Папка {Config.Folders.Count + 1}",
            Left = left ?? (80 + Config.Folders.Count * 40),
            Top = top ?? (80 + Config.Folders.Count * 40),
            Columns = inheritStyleFrom?.Columns ?? 2,
            Rows = inheritStyleFrom?.Rows ?? 2,
            CellSize = inheritStyleFrom?.CellSize ?? 90,
            CornerRadius = inheritStyleFrom?.CornerRadius ?? 28,
            BackgroundHex = inheritStyleFrom?.BackgroundHex ?? "#121216",
            BackgroundOpacity = inheritStyleFrom?.BackgroundOpacity ?? 0.30,
            BlurEnabled = inheritStyleFrom?.BlurEnabled ?? true,
            LiquidGlassEnabled = inheritStyleFrom?.LiquidGlassEnabled ?? true,
            ShowTileBackground = inheritStyleFrom?.ShowTileBackground ?? true,
            TileOpacity = inheritStyleFrom?.TileOpacity ?? 0.16,
            ShowFolderTitle = inheritStyleFrom?.ShowFolderTitle ?? false,
            Items = []
        };

        Config.Folders.Add(folder);
        SaveConfig();
        SpawnFolderWindow(folder);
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
        SaveConfig();
        RebuildTrayMenu();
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
        Config.LiquidGlassFps = Math.Clamp(fps, 5, 60);
        foreach (var fw in _folderWindows)
        {
            fw.UpdateLiquidGlassFps();
        }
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
        catch
        {
            // Avoid crashing UI on transient file lock
        }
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

        RebuildTrayMenu();
    }

    private void RebuildTrayMenu()
    {
        if (_trayIcon == null) return;

        var menu = new System.Windows.Forms.ContextMenuStrip();

        menu.Items.Add("Настройки WinFolders...", null, (_, _) => Dispatcher.BeginInvoke(OpenAppSettings));
        menu.Items.Add("+ Создать новую папку", null, (_, _) => Dispatcher.BeginInvoke(() => CreateNewFolderNear(_folderWindows.LastOrDefault())));

        var foldersMenu = new System.Windows.Forms.ToolStripMenuItem($"Папки ({_folderWindows.Count})");
        if (_folderWindows.Count == 0)
        {
            var emptyItem = new System.Windows.Forms.ToolStripMenuItem("(нет папок)") { Enabled = false };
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

        var snapItem = new System.Windows.Forms.ToolStripMenuItem("Выравнивать по сетке Windows")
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

        var lockItem = new System.Windows.Forms.ToolStripMenuItem("Закрепить позиции папок")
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

        var autostartItem = new System.Windows.Forms.ToolStripMenuItem("Автозапуск с Windows")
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

        menu.Items.Add("Открыть папку конфигурации", null, (_, _) =>
        {
            Directory.CreateDirectory(ConfigService.ConfigDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", ConfigService.ConfigDirectory) { UseShellExecute = true });
        });

        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("Выход", null, (_, _) => Dispatcher.BeginInvoke(Shutdown));

        var old = _trayIcon.ContextMenuStrip;
        _trayIcon.ContextMenuStrip = menu;
        if (old != null)
        {
            // Dispose previous menu asynchronously after any active WinForms Click handler finishes.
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

        string? exePath = Process.GetCurrentProcess().MainModule?.FileName;
        if (!string.IsNullOrEmpty(exePath))
        {
            var associated = Icon.ExtractAssociatedIcon(exePath);
            if (associated != null) return associated;
        }

        return SystemIcons.Application;
    }
}
