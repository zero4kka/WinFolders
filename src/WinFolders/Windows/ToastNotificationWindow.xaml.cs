using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WinFolders.Native;

namespace WinFolders.Windows;

/// <summary>
/// Non-intrusive sleek dark glass toast notification for status feedback and launch warnings.
/// </summary>
public partial class ToastNotificationWindow : Window
{
    private readonly DispatcherTimer _closeTimer;

    private ToastNotificationWindow(string message, int durationMs)
    {
        InitializeComponent();
        ToastText.Text = message;
        SourceInitialized += (_, _) => DesktopWindowHelper.HideFromAltTab(this);

        _closeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(durationMs) };
        _closeTimer.Tick += (_, _) =>
        {
            _closeTimer.Stop();
            var fadeOut = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(180));
            fadeOut.Completed += (_, _) => { try { Close(); } catch { } };
            BeginAnimation(OpacityProperty, fadeOut);
        };

        Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            Left = area.Left + (area.Width - ActualWidth) / 2.0;
            Top = area.Bottom - ActualHeight - 28;
            BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(150)));
            _closeTimer.Start();
        };
    }

    public static void ShowToast(string message, int durationMs = 2200)
    {
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            var toast = new ToastNotificationWindow(message, durationMs);
            toast.Show();
        });
    }
}
