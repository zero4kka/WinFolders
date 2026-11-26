using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Color = System.Windows.Media.Color;

namespace WinFoldersSetup;

public partial class MainWindow : Window
{
    private readonly InstallOptions _options = new();
    private int _currentStep = 0;
    private bool _isInstalling;
    private bool _isClosing;
    private string? _installedExePath;

    private static readonly SolidColorBrush ActiveTileBg = FreezeBrush(Color.FromArgb(65, 59, 130, 246));
    private static readonly SolidColorBrush ActiveTileBorder = FreezeBrush(Color.FromArgb(165, 96, 165, 250));
    private static readonly SolidColorBrush ActiveForeground = FreezeBrush(Color.FromRgb(248, 250, 252));

    private static readonly SolidColorBrush DoneTileBg = FreezeBrush(Color.FromArgb(32, 34, 197, 94));
    private static readonly SolidColorBrush DoneTileBorder = FreezeBrush(Color.FromArgb(95, 74, 222, 128));
    private static readonly SolidColorBrush DoneForeground = FreezeBrush(Color.FromRgb(203, 213, 225));

    private static readonly SolidColorBrush IdleTileBg = FreezeBrush(Color.FromArgb(20, 255, 255, 255));
    private static readonly SolidColorBrush IdleTileBorder = FreezeBrush(Color.FromArgb(26, 255, 255, 255));
    private static readonly SolidColorBrush IdleForeground = FreezeBrush(Color.FromRgb(148, 163, 184));

    public MainWindow()
    {
        InitializeComponent();

        PathTextBox.Text = _options.InstallDirectory;
        UpdateDiskSpace();
        UpdateFolderTiles(animate: false);
        Loaded += OnLoaded;
    }

    private static SolidColorBrush FreezeBrush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
        var sx = new DoubleAnimation(0.90, 1.0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease };
        var sy = new DoubleAnimation(0.90, 1.0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease };
        var op = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(210)) { EasingFunction = ease };
        Timeline.SetDesiredFrameRate(sx, 120);
        Timeline.SetDesiredFrameRate(sy, 120);
        Timeline.SetDesiredFrameRate(op, 120);

        WindowScale.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
        WindowScale.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
        BeginAnimation(OpacityProperty, op);
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            try { DragMove(); } catch { }
        }
    }

    private void UpdateDiskSpace()
    {
        try
        {
            string? root = System.IO.Path.GetPathRoot(PathTextBox.Text.Trim());
            if (!string.IsNullOrEmpty(root))
            {
                var drive = new DriveInfo(root);
                if (drive.IsReady)
                {
                    double freeGb = drive.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                    DiskSpaceText.Text = $"Свободно на диске {drive.Name.TrimEnd('\\')}: {freeGb:F1} ГБ · Требуется < 2 МБ";
                    return;
                }
            }
        }
        catch { }
        DiskSpaceText.Text = "Требуется < 2 МБ";
    }

    private void GoToStep(int nextStep)
    {
        if (nextStep == _currentStep || nextStep < 0 || nextStep > 3) return;
        bool forward = nextStep > _currentStep;
        _currentStep = nextStep;

        StepPathPanel.Visibility = _currentStep == 0 ? Visibility.Visible : Visibility.Collapsed;
        StepOptionsPanel.Visibility = _currentStep == 1 ? Visibility.Visible : Visibility.Collapsed;
        StepInstallPanel.Visibility = _currentStep == 2 ? Visibility.Visible : Visibility.Collapsed;
        StepFinishPanel.Visibility = _currentStep == 3 ? Visibility.Visible : Visibility.Collapsed;

        // Smooth slide + fade transition at 120 FPS
        var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
        var slide = new DoubleAnimation(forward ? 24 : -24, 0, TimeSpan.FromMilliseconds(230)) { EasingFunction = ease };
        var fade = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease };
        Timeline.SetDesiredFrameRate(slide, 120);
        Timeline.SetDesiredFrameRate(fade, 120);
        StepSlideTransform.BeginAnimation(TranslateTransform.XProperty, slide);
        StepContentHost.BeginAnimation(OpacityProperty, fade);

        UpdateNavigationButtons();
        UpdateFolderTiles(animate: true);

        if (_currentStep == 3)
        {
            var pop = new DoubleAnimation(0.5, 1.0, TimeSpan.FromMilliseconds(320))
            {
                EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 }
            };
            Timeline.SetDesiredFrameRate(pop, 120);
            FinishBadgeScale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
            FinishBadgeScale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
        }
    }

    private void UpdateNavigationButtons()
    {
        switch (_currentStep)
        {
            case 0:
                StepIndicatorText.Text = "Шаг 1 из 4 · Выбор папки";
                BackBtn.Visibility = Visibility.Collapsed;
                NextBtn.Visibility = Visibility.Visible;
                NextBtn.IsEnabled = true;
                NextBtn.Content = "Далее";
                break;

            case 1:
                StepIndicatorText.Text = "Шаг 2 из 4 · Настройки";
                BackBtn.Visibility = Visibility.Visible;
                BackBtn.IsEnabled = true;
                NextBtn.Visibility = Visibility.Visible;
                NextBtn.IsEnabled = true;
                NextBtn.Content = "Установить";
                break;

            case 2:
                StepIndicatorText.Text = "Шаг 3 из 4 · Установка";
                BackBtn.Visibility = Visibility.Collapsed;
                NextBtn.Visibility = Visibility.Visible;
                NextBtn.IsEnabled = false;
                NextBtn.Content = "Установка...";
                break;

            case 3:
                StepIndicatorText.Text = "Шаг 4 из 4 · Готово";
                BackBtn.Visibility = Visibility.Collapsed;
                NextBtn.Visibility = Visibility.Visible;
                NextBtn.IsEnabled = true;
                NextBtn.Content = "Завершить";
                break;
        }
    }

    private void UpdateFolderTiles(bool animate)
    {
        ApplyTileVisual(0, Tile0Card, Tile0Scale, Tile0Text, Tile0Icon, Tile0Done, animate);
        ApplyTileVisual(1, Tile1Card, Tile1Scale, Tile1Text, null, Tile1Done, animate);
        ApplyTileVisual(2, Tile2Card, Tile2Scale, Tile2Text, Tile2Icon, Tile2Done, animate);
        ApplyTileVisual(3, Tile3Card, Tile3Scale, Tile3Text, Tile3Icon, null, animate);

        bool canClickSteps = !_isInstalling && _currentStep < 2;
        Tile0Hit.Cursor = canClickSteps ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow;
        Tile1Hit.Cursor = canClickSteps ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow;
    }

    private void ApplyTileVisual(
        int stepIndex,
        Border card,
        ScaleTransform scale,
        TextBlock label,
        System.Windows.Shapes.Path? icon,
        Border? doneBadge,
        bool animate)
    {
        bool isActive = stepIndex == _currentStep;
        bool isDone = stepIndex < _currentStep || (_currentStep == 3 && stepIndex == 3);

        if (isActive && _currentStep != 3)
        {
            card.Background = ActiveTileBg;
            card.BorderBrush = ActiveTileBorder;
            label.Foreground = ActiveForeground;
            if (icon != null) icon.Stroke = ActiveForeground;
        }
        else if (isDone)
        {
            card.Background = DoneTileBg;
            card.BorderBrush = DoneTileBorder;
            label.Foreground = isActive ? ActiveForeground : DoneForeground;
            if (icon != null) icon.Stroke = isActive ? FreezeBrush(Color.FromRgb(74, 222, 128)) : DoneForeground;
        }
        else
        {
            card.Background = IdleTileBg;
            card.BorderBrush = IdleTileBorder;
            label.Foreground = IdleForeground;
            if (icon != null) icon.Stroke = IdleForeground;
        }

        if (doneBadge != null)
        {
            doneBadge.Visibility = stepIndex < _currentStep ? Visibility.Visible : Visibility.Collapsed;
        }

        double targetScale = isActive ? 1.04 : 0.97;
        if (animate)
        {
            var anim = new DoubleAnimation(targetScale, TimeSpan.FromMilliseconds(200))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            Timeline.SetDesiredFrameRate(anim, 120);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
        }
        else
        {
            scale.ScaleX = targetScale;
            scale.ScaleY = targetScale;
        }
    }

    private async Task StartInstallationAsync()
    {
        _options.InstallDirectory = PathTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(_options.InstallDirectory))
        {
            System.Windows.MessageBox.Show("Укажите корректную папку установки.", "WinFolders", MessageBoxButton.OK, MessageBoxImage.Warning);
            GoToStep(0);
            return;
        }

        _options.AutostartWithWindows = AutostartCheck.IsChecked == true;
        _options.CreateStartMenuShortcut = StartMenuCheck.IsChecked == true;
        _options.CreateDesktopShortcut = DesktopCheck.IsChecked == true;
        _options.SnapToWindowsGrid = SnapGridCheck.IsChecked == true;
        _options.EnableLiquidGlass = LiquidGlassCheck.IsChecked == true;

        _isInstalling = true;
        CloseBtn.IsEnabled = false;
        InstallTargetPreview.Text = _options.InstallDirectory;
        ProgressFill.Width = 0;
        ProgressPercentText.Text = "0%";
        GoToStep(2);

        var progress = new Progress<(int Percent, string Status)>(update =>
        {
            InstallStatusText.Text = update.Status;
            ProgressPercentText.Text = $"{update.Percent}%";

            double trackW = ProgressTrack.ActualWidth > 0 ? ProgressTrack.ActualWidth : 340;
            double targetW = Math.Clamp(update.Percent / 100.0, 0.0, 1.0) * trackW;
            var anim = new DoubleAnimation(targetW, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            Timeline.SetDesiredFrameRate(anim, 120);
            ProgressFill.BeginAnimation(WidthProperty, anim);
        });

        try
        {
            _installedExePath = await InstallEngine.InstallAsync(_options, progress);
            FinishSummaryText.Text = $"WinFolders установлен в {_options.InstallDirectory}. Вы сможете менять любые параметры в трее или через меню папки.";
            _isInstalling = false;
            CloseBtn.IsEnabled = true;
            GoToStep(3);
        }
        catch (UnauthorizedAccessException)
        {
            _isInstalling = false;
            CloseBtn.IsEnabled = true;
            System.Windows.MessageBox.Show(
                "Нет прав на запись в выбранную папку.\nВыберите папку в AppData или запустите установщик от имени администратора.",
                "Ошибка доступа",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            GoToStep(0);
        }
        catch (Exception ex)
        {
            _isInstalling = false;
            CloseBtn.IsEnabled = true;
            System.Windows.MessageBox.Show(
                $"Ошибка во время установки:\n{ex.Message}",
                "Ошибка установки",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            GoToStep(0);
        }
    }

    private void Tile0_Click(object sender, MouseButtonEventArgs e)
    {
        if (!_isInstalling && _currentStep < 2) GoToStep(0);
    }

    private void Tile1_Click(object sender, MouseButtonEventArgs e)
    {
        if (!_isInstalling && _currentStep < 2) GoToStep(1);
    }

    private void PathTextBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateDiskSpace();

    private void BrowseBtn_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Выберите папку для установки WinFolders",
            UseDescriptionForTitle = true,
            SelectedPath = Directory.Exists(PathTextBox.Text) ? PathTextBox.Text : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        };

        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
        {
            string picked = dlg.SelectedPath;
            if (!picked.EndsWith("WinFolders", StringComparison.OrdinalIgnoreCase))
            {
                picked = System.IO.Path.Combine(picked, "WinFolders");
            }
            PathTextBox.Text = picked;
        }
    }

    private void PresetLocalAppData_Click(object sender, RoutedEventArgs e)
    {
        PathTextBox.Text = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            "WinFolders");
    }

    private void PresetProgramFiles_Click(object sender, RoutedEventArgs e)
    {
        PathTextBox.Text = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "WinFolders");
    }

    private void BackBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_currentStep == 1) GoToStep(0);
    }

    private async void NextBtn_Click(object sender, RoutedEventArgs e)
    {
        switch (_currentStep)
        {
            case 0:
                GoToStep(1);
                break;

            case 1:
                await StartInstallationAsync();
                break;

            case 3:
                if (LaunchNowCheck.IsChecked == true && !string.IsNullOrWhiteSpace(_installedExePath) && File.Exists(_installedExePath))
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(_installedExePath) { UseShellExecute = true });
                    }
                    catch { }
                }
                AnimatedClose();
                break;
        }
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!_isInstalling) AnimatedClose();
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !_isInstalling) AnimatedClose();
    }

    private void AnimatedClose()
    {
        if (_isClosing) return;
        _isClosing = true;
        IsHitTestVisible = false;

        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var dur = TimeSpan.FromMilliseconds(160);
        var sx = new DoubleAnimation(0.92, dur) { EasingFunction = ease };
        var sy = new DoubleAnimation(0.92, dur) { EasingFunction = ease };
        var op = new DoubleAnimation(0.0, dur) { EasingFunction = ease };
        Timeline.SetDesiredFrameRate(sx, 120);
        Timeline.SetDesiredFrameRate(sy, 120);
        Timeline.SetDesiredFrameRate(op, 120);

        op.Completed += (_, _) => Close();
        WindowScale.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
        WindowScale.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
        BeginAnimation(OpacityProperty, op);
    }
}
