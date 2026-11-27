using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinFolders.Services;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;

namespace WinFolders.Windows;

public partial class AppSettingsWindow : Window
{
    private readonly App _app;
    private bool _isInitializing = true;

    public AppSettingsWindow(App app)
    {
        InitializeComponent();
        _app = app;

        StyleButton(CloseBtn, accent: false, danger: false, radius: 13);
        StyleButton(ExportBtn, accent: false, danger: false, radius: 9);
        StyleButton(ImportBtn, accent: false, danger: false, radius: 9);
        StyleButton(CheckUpdatesBtn, accent: false, danger: false, radius: 9);
        StyleButton(NewFolderBtn, accent: true, danger: false, radius: 10);
        StyleButton(OpenConfigBtn, accent: false, danger: false, radius: 10);
        StyleButton(ExitBtn, accent: false, danger: true, radius: 10);

        LoadState();
        ApplyLocalization();
        _isInitializing = false;
    }

    public void RefreshState()
    {
        _isInitializing = true;
        LoadState();
        ApplyLocalization();
        _isInitializing = false;
    }

    public void ApplyLocalization()
    {
        Title = LocalizationService.T("Настройки WinFolders", "WinFolders Settings");
        SubtitleText.Text = LocalizationService.T("Настройки программы и Windows", "App & Windows settings");
        SecWinLabel.Text = LocalizationService.T("СИСТЕМА WINDOWS", "WINDOWS SYSTEM");
        AutostartLabel.Text = LocalizationService.T("Запускать вместе с Windows", "Start with Windows");
        StartMenuLabel.Text = LocalizationService.T("Ярлык в меню «Пуск»", "Start Menu shortcut");
        SecFoldersLabel.Text = LocalizationService.T("ПОВЕДЕНИЕ ПАПОК", "FOLDER BEHAVIOR");
        HotkeyLabel.Text = LocalizationService.T("Поверх окон (Ctrl+Alt+Space)", "Bring to front (Ctrl+Alt+Space)");
        SnapLabel.Text = LocalizationService.T("Выравнивание по сетке Windows", "Snap to Windows grid");
        LockLabel.Text = LocalizationService.T("Закрепить позиции папок", "Lock folder positions");
        PauseFsLabel.Text = LocalizationService.T("Пауза Liquid Glass на весь экран", "Pause Liquid Glass in fullscreen");

        ExportBtn.Content = LocalizationService.T("Экспорт", "Export");
        ImportBtn.Content = LocalizationService.T("Импорт", "Import");
        CheckUpdatesBtn.Content = LocalizationService.T("Обновления", "Updates");
        NewFolderBtn.Content = LocalizationService.T("+ Папка", "+ Folder");
        OpenConfigBtn.Content = LocalizationService.T("Конфиг", "Config");
        ExitBtn.Content = LocalizationService.T("Выход", "Exit");

        HighlightLanguageButtons();
    }

    private void HighlightLanguageButtons()
    {
        string lang = (_app.Config.Language ?? "auto").ToLowerInvariant();
        StyleButton(LangAutoBtn, accent: lang == "auto", danger: false, radius: 7);
        StyleButton(LangRuBtn, accent: lang == "ru", danger: false, radius: 7);
        StyleButton(LangEnBtn, accent: lang == "en", danger: false, radius: 7);
    }

    private void LoadState()
    {
        AutostartCheck.IsChecked = AutostartService.IsEnabled();
        StartMenuCheck.IsChecked = ShortcutCreatorService.HasStartMenuShortcut();
        OverlayHotkeyCheck.IsChecked = _app.Config.EnableOverlayHotkey;
        SnapGridCheck.IsChecked = _app.Config.SnapToWindowsGrid;
        LockPosCheck.IsChecked = _app.Config.LockPositions;
        PauseFsCheck.IsChecked = _app.Config.PauseLiquidGlassInFullscreen;

        int fps = Math.Clamp(_app.Config.LiquidGlassFps, 5, 60);
        FpsSlider.Value = fps;
        FpsValText.Text = $"{fps} FPS";
    }

    private static void StyleButton(System.Windows.Controls.Button btn, bool accent, bool danger, double radius)
    {
        SolidColorBrush normalBg;
        SolidColorBrush hoverBg;
        SolidColorBrush fg;

        if (accent)
        {
            normalBg = new SolidColorBrush(Color.FromArgb(225, 37, 99, 235));
            hoverBg = new SolidColorBrush(Color.FromArgb(250, 59, 130, 246));
            fg = System.Windows.Media.Brushes.White;
        }
        else if (danger)
        {
            normalBg = new SolidColorBrush(Color.FromArgb(42, 239, 68, 68));
            hoverBg = new SolidColorBrush(Color.FromArgb(85, 239, 68, 68));
            fg = new SolidColorBrush(Color.FromRgb(252, 165, 165));
        }
        else
        {
            normalBg = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255));
            hoverBg = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255));
            fg = new SolidColorBrush(Color.FromRgb(226, 232, 240));
        }

        normalBg.Freeze();
        hoverBg.Freeze();
        if (!fg.IsFrozen) fg.Freeze();

        btn.Background = normalBg;
        btn.Foreground = fg;
        btn.BorderThickness = new Thickness(0);
        btn.Cursor = Cursors.Hand;

        var template = new ControlTemplate(typeof(System.Windows.Controls.Button));
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.Name = "Bd";
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(System.Windows.Controls.Control.BackgroundProperty));
        bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(System.Windows.Controls.Control.PaddingProperty));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        template.VisualTree = bd;

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "Bd"));
        template.Triggers.Add(hover);

        btn.Template = template;
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            try { DragMove(); } catch { }
        }
    }

    private void AutostartCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        AutostartService.SetEnabled(AutostartCheck.IsChecked == true);
        _app.RefreshTrayMenu();
    }

    private void StartMenuCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        ShortcutCreatorService.SetStartMenuShortcut(StartMenuCheck.IsChecked == true);
    }

    private void OverlayHotkeyCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _app.SetOverlayHotkeyEnabled(OverlayHotkeyCheck.IsChecked == true);
    }

    private void SnapGridCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _app.SetSnapToWindowsGrid(SnapGridCheck.IsChecked == true);
    }

    private void LockPosCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _app.SetLockPositions(LockPosCheck.IsChecked == true);
    }

    private void PauseFsCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _app.SetPauseLiquidGlassInFullscreen(PauseFsCheck.IsChecked == true);
    }

    private void FpsSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing) return;
        int fps = (int)Math.Round(FpsSlider.Value);
        FpsValText.Text = $"{fps} FPS";
        _app.SetLiquidGlassFps(fps);
    }

    private void LangAuto_Click(object sender, RoutedEventArgs e) => _app.SetLanguage("auto");
    private void LangRu_Click(object sender, RoutedEventArgs e) => _app.SetLanguage("ru");
    private void LangEn_Click(object sender, RoutedEventArgs e) => _app.SetLanguage("en");

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesBtn.IsEnabled = false;
        CheckUpdatesBtn.Content = "...";
        try
        {
            var result = await UpdateCheckerService.CheckForUpdatesAsync();
            if (!result.Success)
            {
                ToastNotificationWindow.ShowToast(LocalizationService.T("Не удалось проверить обновления", "Could not check for updates"));
                return;
            }

            if (result.UpdateAvailable)
            {
                if (ThemedDialog.Confirm(
                    LocalizationService.T($"Доступна версия v{result.LatestVersion}", $"Version v{result.LatestVersion} available"),
                    LocalizationService.T(
                        $"Сейчас установлена v{UpdateCheckerService.CurrentVersion}. Открыть страницу релиза на GitHub для скачивания?",
                        $"Current version is v{UpdateCheckerService.CurrentVersion}. Open GitHub Releases to download?"),
                    LocalizationService.T("Открыть GitHub", "Open GitHub"),
                    LocalizationService.T("Позже", "Later"),
                    danger: false))
                {
                    Process.Start(new ProcessStartInfo(result.ReleaseUrl) { UseShellExecute = true });
                }
            }
            else
            {
                ToastNotificationWindow.ShowToast(LocalizationService.T(
                    $"У вас последняя версия (v{UpdateCheckerService.CurrentVersion})",
                    $"You are up to date (v{UpdateCheckerService.CurrentVersion})"));
            }
        }
        finally
        {
            CheckUpdatesBtn.IsEnabled = true;
            CheckUpdatesBtn.Content = LocalizationService.T("Обновления", "Updates");
        }
    }

    private void Export_Click(object sender, RoutedEventArgs e) => _app.ExportConfig();
    private void Import_Click(object sender, RoutedEventArgs e) => _app.ImportConfig();
    private void NewFolder_Click(object sender, RoutedEventArgs e) => _app.CreateNewFolderNear();

    private void OpenConfig_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(ConfigService.ConfigDirectory);
        Process.Start(new ProcessStartInfo("explorer.exe", ConfigService.ConfigDirectory) { UseShellExecute = true });
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => _app.Shutdown();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
    }
}
