using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;

namespace WinFolders.Windows;

/// <summary>
/// Minimalist dark-glass replacement for legacy Win32 MessageBox dialogs.
/// </summary>
public partial class ThemedDialog : Window
{
    public bool Confirmed { get; private set; }

    private ThemedDialog(string title, string message, string primaryText, string? secondaryText, bool dangerPrimary)
    {
        InitializeComponent();
        TitleText.Text = title;
        MessageText.Text = message;
        PrimaryBtn.Content = primaryText;

        if (!string.IsNullOrWhiteSpace(secondaryText))
        {
            SecondaryBtn.Content = secondaryText;
            SecondaryBtn.Visibility = Visibility.Visible;
        }

        StyleButton(PrimaryBtn, accent: !dangerPrimary, danger: dangerPrimary);
        StyleButton(SecondaryBtn, accent: false, danger: false);

        Loaded += (_, _) =>
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var dur = TimeSpan.FromMilliseconds(160);
            CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.92, 1.0, dur) { EasingFunction = ease });
            CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.92, 1.0, dur) { EasingFunction = ease });
            BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, dur) { EasingFunction = ease });
        };
    }

    public static bool Confirm(string title, string message, string confirmText = "Удалить", string cancelText = "Отмена", bool danger = true)
    {
        var dlg = new ThemedDialog(title, message, confirmText, cancelText, danger);
        dlg.ShowDialog();
        return dlg.Confirmed;
    }

    public static void Info(string title, string message, string okText = "Понятно")
    {
        var dlg = new ThemedDialog(title, message, okText, null, false);
        dlg.ShowDialog();
    }

    private static void StyleButton(System.Windows.Controls.Button btn, bool accent, bool danger)
    {
        SolidColorBrush normalBg;
        SolidColorBrush hoverBg;
        SolidColorBrush fg;

        if (danger)
        {
            normalBg = new SolidColorBrush(Color.FromArgb(215, 220, 38, 38));
            hoverBg = new SolidColorBrush(Color.FromArgb(245, 239, 68, 68));
            fg = System.Windows.Media.Brushes.White;
        }
        else if (accent)
        {
            normalBg = new SolidColorBrush(Color.FromArgb(225, 37, 99, 235));
            hoverBg = new SolidColorBrush(Color.FromArgb(250, 59, 130, 246));
            fg = System.Windows.Media.Brushes.White;
        }
        else
        {
            normalBg = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255));
            hoverBg = new SolidColorBrush(Color.FromArgb(48, 255, 255, 255));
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
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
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

    private void PrimaryBtn_Click(object sender, RoutedEventArgs e)
    {
        Confirmed = true;
        Close();
    }

    private void SecondaryBtn_Click(object sender, RoutedEventArgs e)
    {
        Confirmed = false;
        Close();
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Confirmed = false;
            Close();
        }
        else if (e.Key == Key.Enter)
        {
            Confirmed = true;
            Close();
        }
    }
}
