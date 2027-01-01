using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WinFolders.Models;
using WinFolders.Native;
using WinFolders.Services;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using Image = System.Windows.Controls.Image;

namespace WinFolders.Windows;

public partial class EditItemWindow : Window
{
    private readonly ShortcutItem _item;
    private string? _pendingCustomIcon;

    public bool Saved { get; private set; }

    public EditItemWindow(ShortcutItem item)
    {
        InitializeComponent();
        _item = item;
        _pendingCustomIcon = item.CustomIconPath;

        NameBox.Text = item.Name;
        TargetBox.Text = item.TargetPath;
        ArgsBox.Text = item.Arguments ?? string.Empty;
        ApplyLocalization();
        BuildBuiltInIconPicker();
        RefreshPreview();

        StyleButton(CloseBtn, accent: false, radius: 13);
        StyleButton(PickIconBtn, accent: false, radius: 9);
        StyleButton(ResetIconBtn, accent: false, radius: 9);
        StyleButton(CancelBtn, accent: false, radius: 10);
        StyleButton(SaveBtn, accent: true, radius: 10);

        Loaded += (_, _) =>
        {
            BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(150)));
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    private void RefreshPreview()
    {
        string targetForPreview = string.IsNullOrWhiteSpace(TargetBox.Text) ? _item.TargetPath : TargetBox.Text.Trim();
        IconPreview.Source = IconExtractor.GetIcon(targetForPreview, _pendingCustomIcon, 96);
        ResetIconBtn.IsEnabled = !string.IsNullOrWhiteSpace(_pendingCustomIcon);
        HighlightActiveBuiltInIcon();
    }

    private void BuildBuiltInIconPicker()
    {
        BuiltInIconsPanel.Children.Clear();
        var iconTint = Color.FromRgb(236, 238, 242);

        foreach (var desc in BuiltInIcons.All)
        {
            string iconPath = BuiltInIcons.MakePath(desc.Id);
            var img = new Image
            {
                Source = BuiltInIcons.Render(desc.Id, 64, iconTint),
                Width = 20,
                Height = 20,
                Stretch = Stretch.Uniform
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

            var btn = new System.Windows.Controls.Button
            {
                Width = 34,
                Height = 34,
                Margin = new Thickness(0, 0, 5, 5),
                Tag = iconPath,
                ToolTip = LocalizationService.T(desc.LabelRu, desc.LabelEn),
                Cursor = Cursors.Hand,
                Content = img
            };
            btn.Click += (_, _) =>
            {
                _pendingCustomIcon = iconPath;
                RefreshPreview();
            };

            BuiltInIconsPanel.Children.Add(btn);
        }

        HighlightActiveBuiltInIcon();
    }

    private void HighlightActiveBuiltInIcon()
    {
        foreach (var child in BuiltInIconsPanel.Children)
        {
            if (child is System.Windows.Controls.Button btn && btn.Tag is string tag)
            {
                bool active = string.Equals(_pendingCustomIcon, tag, StringComparison.OrdinalIgnoreCase);
                StyleButton(btn, accent: active, radius: 10);
            }
        }
    }

    private static void StyleButton(System.Windows.Controls.Button btn, bool accent, double radius)
    {
        var normalBg = accent
            ? new SolidColorBrush(Color.FromArgb(225, 37, 99, 235))
            : new SolidColorBrush(Color.FromArgb(26, 255, 255, 255));
        var hoverBg = accent
            ? new SolidColorBrush(Color.FromArgb(250, 59, 130, 246))
            : new SolidColorBrush(Color.FromArgb(46, 255, 255, 255));
        var fg = accent ? System.Windows.Media.Brushes.White : new SolidColorBrush(Color.FromRgb(226, 232, 240));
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

    private void ApplyLocalization()
    {
        Title = LocalizationService.T("Изменить ярлык", "Edit shortcut");
        HeaderTitleText.Text = LocalizationService.T("Редактирование ярлыка", "Edit shortcut");
        HeaderSubtitleText.Text = LocalizationService.T("Имя, ссылка/путь и своя иконка", "Name, URL/path and custom icon");
        NameLabel.Text = LocalizationService.T("НАЗВАНИЕ", "NAME");
        TargetLabel.Text = LocalizationService.T("ПУТЬ ИЛИ ССЫЛКА (URL)", "PATH OR URL");
        ArgsLabel.Text = LocalizationService.T("АРГУМЕНТЫ ЗАПУСКА (НЕОБЯЗАТЕЛЬНО)", "LAUNCH ARGUMENTS (OPTIONAL)");
        BuiltInIconsLabel.Text = LocalizationService.T("ВСТРОЕННЫЕ ИКОНКИ", "BUILT-IN ICONS");
        IconLabel.Text = LocalizationService.T("СВОЙ ФАЙЛ ИКОНКИ", "CUSTOM ICON FILE");
        PickIconBtn.Content = LocalizationService.T("Выбрать файл...", "Choose file...");
        ResetIconBtn.Content = LocalizationService.T("Сбросить", "Reset");
        CancelBtn.Content = LocalizationService.T("Отмена", "Cancel");
        SaveBtn.Content = LocalizationService.T("Сохранить", "Save");
    }

    private void PickIcon_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = LocalizationService.T("Выберите иконку (PNG, ICO, JPG, EXE)", "Choose an icon (PNG, ICO, JPG, EXE)"),
            Filter = LocalizationService.T(
                "Иконки и изображения (*.png;*.ico;*.jpg;*.jpeg;*.exe)|*.png;*.ico;*.jpg;*.jpeg;*.exe|Все файлы (*.*)|*.*",
                "Icons & images (*.png;*.ico;*.jpg;*.jpeg;*.exe)|*.png;*.ico;*.jpg;*.jpeg;*.exe|All files (*.*)|*.*")
        };

        if (dlg.ShowDialog() == true)
        {
            IconExtractor.InvalidatePath(_pendingCustomIcon);
            _pendingCustomIcon = dlg.FileName;
            IconExtractor.InvalidatePath(_pendingCustomIcon);
            RefreshPreview();
        }
    }

    private void ResetIcon_Click(object sender, RoutedEventArgs e)
    {
        IconExtractor.InvalidatePath(_pendingCustomIcon);
        _pendingCustomIcon = null;
        IconExtractor.InvalidatePath(_item.TargetPath);
        RefreshPreview();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        string newName = NameBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(newName))
            _item.Name = newName;

        string newTarget = TargetBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(newTarget))
            _item.TargetPath = AppLauncher.NormalizeTargetPath(newTarget);

        string newArgs = ArgsBox.Text.Trim();
        _item.Arguments = string.IsNullOrWhiteSpace(newArgs) ? null : newArgs;
        _item.CustomIconPath = _pendingCustomIcon;

        Saved = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
        else if (e.Key == Key.Enter) Save_Click(sender, e);
    }
}
