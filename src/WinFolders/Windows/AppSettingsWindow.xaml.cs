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
        StyleButton(NewFolderBtn, accent: true, danger: false, radius: 10);
        StyleButton(OpenConfigBtn, accent: false, danger: false, radius: 10);
        StyleButton(ExitBtn, accent: false, danger: true, radius: 10);

        LoadState();
        _isInitializing = false;
    }

    public void RefreshState()
    {
        _isInitializing = true;
        LoadState();
        _isInitializing = false;
    }

    private void LoadState()
    {
        AutostartCheck.IsChecked = AutostartService.IsEnabled();
        StartMenuCheck.IsChecked = ShortcutCreatorService.HasStartMenuShortcut();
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
