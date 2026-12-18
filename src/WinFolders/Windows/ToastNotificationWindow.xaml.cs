using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WinFolders.Native;

namespace WinFolders.Windows;

/// <summary>
/// Non-intrusive dark glass toast notification with optional interactive action button (e.g. Undo).
/// </summary>
public partial class ToastNotificationWindow : Window
{
    private readonly DispatcherTimer _closeTimer;
    private readonly Action? _onAction;
    private bool _actionInvoked;
    private bool _closing;

    private ToastNotificationWindow(string message, int durationMs, string? actionText, Action? onAction)
    {
        InitializeComponent();
        ToastText.Text = message;
        _onAction = onAction;

        if (!string.IsNullOrWhiteSpace(actionText) && onAction != null)
        {
            ActionBtn.Content = actionText;
            ActionBtn.Visibility = Visibility.Visible;
            IsHitTestVisible = true;
        }

        SourceInitialized += (_, _) => DesktopWindowHelper.HideFromAltTab(this);

        _closeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(durationMs) };
        _closeTimer.Tick += (_, _) => Dismiss();

        Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            Left = area.Left + (area.Width - ActualWidth) / 2.0;
            Top = area.Bottom - ActualHeight - 28;
            BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(150)));
            _closeTimer.Start();
        };
    }

    private void ActionBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_actionInvoked) return;
        _actionInvoked = true;
        try { _onAction?.Invoke(); } catch { }
        Dismiss();
    }

    private void Dismiss()
    {
        if (_closing) return;
        _closing = true;
        _closeTimer.Stop();
        var fadeOut = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(180));
        fadeOut.Completed += (_, _) => { try { Close(); } catch { } };
        BeginAnimation(OpacityProperty, fadeOut);
    }

    public static void ShowToast(string message, int durationMs = 2200)
    {
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            var toast = new ToastNotificationWindow(message, durationMs, null, null);
            toast.Show();
        });
    }

    public static void ShowActionToast(string message, string actionText, Action onAction, int durationMs = 4500)
    {
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            var toast = new ToastNotificationWindow(message, durationMs, actionText, onAction);
            toast.Show();
        });
    }
}
