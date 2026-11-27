using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinFolders.Installer;
using WinFolders.Services;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;

namespace WinFolders.Windows;

public partial class UpdateWindow : Window
{
    private readonly App _app;
    private readonly UpdateCheckResult _update;
    private CancellationTokenSource? _downloadCts;
    private bool _isDownloading;

    public UpdateWindow(App app, UpdateCheckResult update)
    {
        InitializeComponent();
        _app = app;
        _update = update;

        StyleButton(CloseBtn, accent: false, radius: 13);
        StyleButton(OpenGitHubBtn, accent: false, radius: 10);
        StyleButton(LaterBtn, accent: false, radius: 10);
        StyleButton(UpdateNowBtn, accent: true, radius: 10);

        ApplyContent();
    }

    private void ApplyContent()
    {
        Title = LocalizationService.T("Обновление WinFolders", "WinFolders Update");
        HeaderTitleText.Text = LocalizationService.T("Доступно обновление", "Update available");
        VersionBadgeText.Text = $"v{UpdateCheckerService.CurrentVersion} → v{_update.LatestVersion}";

        if (_update.BestAsset is { } asset)
        {
            string kind = asset.Name.Contains("light", StringComparison.OrdinalIgnoreCase)
                ? LocalizationService.T("быстрое обновление", "quick update")
                : LocalizationService.T("полный пакет", "full package");
            SizeBadgeText.Text = asset.SizeBytes > 0
                ? $"~{UpdateCheckerService.FormatSize(asset.SizeBytes)} · {kind}"
                : kind;
        }
        else
        {
            SizeBadgeText.Text = LocalizationService.T("ручная загрузка с GitHub", "manual GitHub download");
        }

        NotesText.Text = !string.IsNullOrWhiteSpace(_update.ReleaseNotes)
            ? _update.ReleaseNotes
            : LocalizationService.T(
                $"Вышла новая версия WinFolders v{_update.LatestVersion}. Нажмите «Обновить сейчас», чтобы автоматически скачать и установить обновление. Все ваши папки и настройки сохранятся.",
                $"WinFolders v{_update.LatestVersion} is now available. Click \"Update now\" to download and install automatically. All your folders and settings will be preserved.");

        OpenGitHubBtn.Content = "GitHub";
        LaterBtn.Content = LocalizationService.T("Позже", "Later");
        UpdateNowBtn.Content = _update.BestAsset.HasValue
            ? LocalizationService.T("Обновить сейчас", "Update now")
            : LocalizationService.T("Открыть GitHub", "Open GitHub");
    }

    private async void UpdateNow_Click(object sender, RoutedEventArgs e)
    {
        if (_isDownloading) return;

        if (_update.BestAsset is not { } asset)
        {
            OpenReleasePage();
            Close();
            return;
        }

        _isDownloading = true;
        _downloadCts = new CancellationTokenSource();

        ErrorBanner.Visibility = Visibility.Collapsed;
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressFill.Width = 0;
        ProgressPercentText.Text = "0%";
        ProgressStatusText.Text = LocalizationService.T("Подключение к GitHub...", "Connecting to GitHub...");

        UpdateNowBtn.IsEnabled = false;
        UpdateNowBtn.Content = LocalizationService.T("Скачивание...", "Downloading...");
        LaterBtn.Content = LocalizationService.T("Отмена", "Cancel");

        var progress = new Progress<UpdateDownloadProgress>(p =>
        {
            ProgressStatusText.Text = p.StatusText;
            ProgressPercentText.Text = $"{Math.Round(p.Percent):F0}%";
            double trackWidth = ProgressTrack.ActualWidth;
            if (trackWidth > 0)
            {
                ProgressFill.Width = Math.Clamp(trackWidth * (p.Percent / 100.0), 0, trackWidth);
            }
        });

        try
        {
            string downloadedExe = await UpdateCheckerService.DownloadUpdateAsync(
                asset,
                _update.LatestVersion,
                progress,
                _downloadCts.Token);

            ProgressStatusText.Text = LocalizationService.T("Запуск обновления и перезапуск...", "Applying update & restarting...");
            ProgressPercentText.Text = "100%";

            bool launched = InstallEngine.LaunchDownloadedUpdater(downloadedExe);
            if (!launched)
            {
                throw new InvalidOperationException(LocalizationService.T(
                    "Запуск обновления был отменён (возможно, отклонён запрос прав администратора).",
                    "Update launch was cancelled (administrator permission may have been declined)."));
            }

            _isDownloading = false;
            _app.Shutdown();
        }
        catch (OperationCanceledException)
        {
            _isDownloading = false;
            ProgressPanel.Visibility = Visibility.Collapsed;
            ResetButtons();
        }
        catch (Exception ex)
        {
            _isDownloading = false;
            ProgressPanel.Visibility = Visibility.Collapsed;
            ErrorText.Text = LocalizationService.T(
                $"Не удалось обновиться автоматически: {ex.Message}\nВы можете скачать обновление вручную на GitHub.",
                $"Automatic update failed: {ex.Message}\nYou can still download the update manually on GitHub.");
            ErrorBanner.Visibility = Visibility.Visible;
            ResetButtons();
        }
        finally
        {
            _downloadCts?.Dispose();
            _downloadCts = null;
        }
    }

    private void ResetButtons()
    {
        UpdateNowBtn.IsEnabled = true;
        UpdateNowBtn.Content = LocalizationService.T("Повторить", "Retry");
        LaterBtn.Content = LocalizationService.T("Позже", "Later");
    }

    private void Later_Click(object sender, RoutedEventArgs e)
    {
        if (_isDownloading)
        {
            _downloadCts?.Cancel();
            return;
        }
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        if (_isDownloading)
        {
            _downloadCts?.Cancel();
        }
        Close();
    }

    private void OpenGitHub_Click(object sender, RoutedEventArgs e) => OpenReleasePage();

    private void OpenReleasePage()
    {
        try
        {
            Process.Start(new ProcessStartInfo(_update.ReleaseUrl) { UseShellExecute = true });
        }
        catch { }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            try { DragMove(); } catch { }
        }
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close_Click(sender, e);
    }

    private static void StyleButton(System.Windows.Controls.Button btn, bool accent, double radius)
    {
        SolidColorBrush normalBg;
        SolidColorBrush hoverBg;
        SolidColorBrush fg;

        if (accent)
        {
            normalBg = new SolidColorBrush(Color.FromArgb(230, 37, 99, 235));
            hoverBg = new SolidColorBrush(Color.FromArgb(255, 59, 130, 246));
            fg = System.Windows.Media.Brushes.White;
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

        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5));
        template.Triggers.Add(disabled);

        btn.Template = template;
    }
}
