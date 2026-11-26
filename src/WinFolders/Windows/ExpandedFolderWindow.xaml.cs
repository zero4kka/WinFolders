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
using DragEventArgs = System.Windows.DragEventArgs;
using Image = System.Windows.Controls.Image;
using Orientation = System.Windows.Controls.Orientation;

namespace WinFolders.Windows;

public partial class ExpandedFolderWindow : Window
{
    private readonly FolderWindow _ownerFolderWindow;
    private readonly FolderModel _folder;
    private readonly App _app;
    private bool _suppressDeactivateClose;
    private double _originOffsetX;
    private double _originOffsetY;

    private const double TileWidth = 92;
    private const double TileHeight = 96;
    private const int ColumnsInPopup = 4;

    public ExpandedFolderWindow(FolderWindow ownerFolderWindow, App app)
    {
        InitializeComponent();
        _ownerFolderWindow = ownerFolderWindow;
        _folder = ownerFolderWindow.Folder;
        _app = app;

        SourceInitialized += (_, _) => DesktopWindowHelper.HideFromAltTab(this);
        SizeChanged += (_, _) => UpdateClip();
        Loaded += OnLoaded;

        ComputeBounds();
        CaptureBackdropBeforeShow();
        ApplyStyleAndRender();
    }

    private void ComputeBounds()
    {
        int itemCount = Math.Max(1, _folder.Items.Count);
        int visibleCols = Math.Clamp(itemCount, 3, ColumnsInPopup);
        int rows = (int)Math.Ceiling(itemCount / (double)visibleCols);
        int visibleRows = Math.Clamp(rows, 1, 4);

        Width = visibleCols * TileWidth + 52;
        Height = visibleRows * TileHeight + 82;

        double centerX = _ownerFolderWindow.Left + _ownerFolderWindow.Width / 2.0;
        double centerY = _ownerFolderWindow.Top + _ownerFolderWindow.Height / 2.0;

        double targetLeft = centerX - Width / 2.0;
        double targetTop = centerY - Height / 2.0;

        var dpi = VisualTreeHelper.GetDpi(_ownerFolderWindow);
        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(
            (int)(centerX * dpi.DpiScaleX),
            (int)(centerY * dpi.DpiScaleY)));

        double workLeft = screen.WorkingArea.Left / dpi.DpiScaleX;
        double workTop = screen.WorkingArea.Top / dpi.DpiScaleY;
        double workRight = screen.WorkingArea.Right / dpi.DpiScaleX;
        double workBottom = screen.WorkingArea.Bottom / dpi.DpiScaleY;

        Left = Math.Clamp(targetLeft, workLeft + 12, Math.Max(workLeft + 12, workRight - Width - 12));
        Top = Math.Clamp(targetTop, workTop + 12, Math.Max(workTop + 12, workBottom - Height - 12));

        // Vector from expanded popup center back to the collapsed folder center for natural morph glide
        double popupCenterX = Left + Width / 2.0;
        double popupCenterY = Top + Height / 2.0;
        _originOffsetX = Math.Clamp((centerX - popupCenterX) * 0.45, -120, 120);
        _originOffsetY = Math.Clamp((centerY - popupCenterY) * 0.45, -120, 120);
    }

    private void CaptureBackdropBeforeShow()
    {
        if (!_folder.BlurEnabled)
        {
            BackdropCanvas.Visibility = Visibility.Collapsed;
            return;
        }

        BackdropCanvas.Visibility = Visibility.Visible;
        var dpi = VisualTreeHelper.GetDpi(_ownerFolderWindow);
        Canvas.SetLeft(BackdropImage, -DesktopBackdropService.BlurEdgeMarginDip);
        Canvas.SetTop(BackdropImage, -DesktopBackdropService.BlurEdgeMarginDip);

        // Capture live screen right underneath before this popup appears
        var live = DesktopBackdropService.CaptureLiveBackdrop(Left, Top, Width, Height, dpi);
        if (live != null)
        {
            BackdropImage.Width = Width + DesktopBackdropService.BlurEdgeMarginDip * 2;
            BackdropImage.Height = Height + DesktopBackdropService.BlurEdgeMarginDip * 2;
            BackdropImage.Stretch = Stretch.Fill;
            BackdropImage.Source = live;
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateClip();

        // Cache the entire visual tree into a single GPU surface during the open morph for silky 120 FPS
        ClipHost.CacheMode = new BitmapCache { EnableClearType = true, RenderAtScale = 1.0 };

        var morphEase = new QuinticEase { EasingMode = EasingMode.EaseOut };
        var fadeEase = new CubicEase { EasingMode = EasingMode.EaseOut };
        var morphDur = TimeSpan.FromMilliseconds(240);
        var fadeDur = TimeSpan.FromMilliseconds(180);

        var sx = new DoubleAnimation(0.78, 1.0, morphDur) { EasingFunction = morphEase };
        var sy = new DoubleAnimation(0.78, 1.0, morphDur) { EasingFunction = morphEase };
        var tx = new DoubleAnimation(_originOffsetX, 0.0, morphDur) { EasingFunction = morphEase };
        var ty = new DoubleAnimation(_originOffsetY, 0.0, morphDur) { EasingFunction = morphEase };
        var op = new DoubleAnimation(0.0, 1.0, fadeDur) { EasingFunction = fadeEase };

        Timeline.SetDesiredFrameRate(sx, 120);
        Timeline.SetDesiredFrameRate(sy, 120);
        Timeline.SetDesiredFrameRate(tx, 120);
        Timeline.SetDesiredFrameRate(ty, 120);
        Timeline.SetDesiredFrameRate(op, 120);

        sx.Completed += (_, _) =>
        {
            if (!_closing) ClipHost.CacheMode = null;
        };

        PopupScale.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
        PopupScale.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
        PopupTranslate.BeginAnimation(TranslateTransform.XProperty, tx);
        PopupTranslate.BeginAnimation(TranslateTransform.YProperty, ty);
        BeginAnimation(OpacityProperty, op);
    }

    private void UpdateClip()
    {
        double w = ClipHost.ActualWidth;
        double h = ClipHost.ActualHeight;
        if (w <= 0 || h <= 0) return;

        double r = Math.Clamp(_folder.CornerRadius, 0, Math.Min(w, h) / 2.0);
        // Clip only the blurred backdrop canvas so RootBorder's smooth 1px rounded border is never sliced off
        BackdropCanvas.Clip = new RectangleGeometry(new Rect(0.5, 0.5, Math.Max(0, w - 1), Math.Max(0, h - 1)), r, r);
    }

    public void ApplyStyleAndRender()
    {
        bool isLight = _folder.IsLightTheme();
        var baseColor = _folder.ParseBackgroundColor();

        double expandedOpacity = Math.Clamp(_folder.BackgroundOpacity + 0.30, 0.48, 0.92);
        byte alpha = (byte)Math.Round(expandedOpacity * 255);

        double r = Math.Clamp(_folder.CornerRadius, 0, 40);
        RootBorder.CornerRadius = new CornerRadius(r);
        RootBorder.Background = new SolidColorBrush(Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B));
        RootBorder.BorderBrush = new SolidColorBrush(isLight
            ? Color.FromArgb(160, 255, 255, 255)
            : Color.FromArgb(56, 255, 255, 255));

        var textBrush = new SolidColorBrush(isLight
            ? Color.FromArgb(235, 15, 23, 42)
            : Color.FromArgb(240, 255, 255, 255));

        FolderTitleText.Text = _folder.Name;
        FolderTitleText.Foreground = textBrush;

        StyleHeaderButton(AddButton, isLight);
        StyleHeaderButton(SettingsButton, isLight);
        StyleHeaderButton(CloseButton, isLight);

        ItemsPanel.Children.Clear();
        if (_folder.Items.Count == 0)
        {
            var emptyHint = new TextBlock
            {
                Text = "Папка пуста — нажмите «+» или перетащите ярлыки сюда",
                Foreground = new SolidColorBrush(isLight ? Color.FromArgb(160, 15, 23, 42) : Color.FromArgb(170, 255, 255, 255)),
                FontSize = 12,
                Margin = new Thickness(8, 24, 8, 24),
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Width = Math.Max(200, Width - 56)
            };
            ItemsPanel.Children.Add(emptyHint);
            return;
        }

        foreach (var item in _folder.Items)
        {
            ItemsPanel.Children.Add(CreateExpandedItemTile(item, isLight, textBrush));
        }
    }

    private static void StyleHeaderButton(System.Windows.Controls.Button btn, bool isLight)
    {
        // Lighter, airier minimalist button chrome: ultra-subtle resting state, clean soft pill on hover
        var bg = new SolidColorBrush(isLight ? Color.FromArgb(12, 15, 23, 42) : Color.FromArgb(14, 255, 255, 255));
        var hoverBg = new SolidColorBrush(isLight ? Color.FromArgb(30, 15, 23, 42) : Color.FromArgb(36, 255, 255, 255));
        var fg = new SolidColorBrush(isLight ? Color.FromArgb(195, 15, 23, 42) : Color.FromArgb(205, 255, 255, 255));
        bg.Freeze();
        hoverBg.Freeze();
        fg.Freeze();

        btn.Background = bg;
        btn.Foreground = fg;
        btn.BorderThickness = new Thickness(0);
        btn.Cursor = Cursors.Hand;

        var template = new ControlTemplate(typeof(System.Windows.Controls.Button));
        var bdFactory = new FrameworkElementFactory(typeof(Border));
        bdFactory.Name = "Bd";
        bdFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(14));
        bdFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(System.Windows.Controls.Control.BackgroundProperty));
        var cpFactory = new FrameworkElementFactory(typeof(ContentPresenter));
        cpFactory.SetValue(FrameworkElement.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
        cpFactory.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        bdFactory.AppendChild(cpFactory);
        template.VisualTree = bdFactory;

        var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "Bd"));
        template.Triggers.Add(hoverTrigger);

        btn.Template = template;
    }

    private Border CreateExpandedItemTile(ShortcutItem item, bool isLight, SolidColorBrush textBrush)
    {
        var normalBg = System.Windows.Media.Brushes.Transparent;
        var hoverBg = new SolidColorBrush(isLight ? Color.FromArgb(26, 0, 0, 0) : Color.FromArgb(32, 255, 255, 255));

        var img = new Image
        {
            Source = IconExtractor.GetIcon(item.TargetPath, item.CustomIconPath, 128),
            Width = 46,
            Height = 46,
            Stretch = Stretch.Uniform
        };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

        var iconContainer = new Border
        {
            Width = 60,
            Height = 60,
            CornerRadius = new CornerRadius(16),
            Background = _folder.ShowTileBackground
                ? new SolidColorBrush(isLight ? Color.FromArgb(30, 0, 0, 0) : Color.FromArgb(32, 255, 255, 255))
                : System.Windows.Media.Brushes.Transparent,
            BorderBrush = _folder.ShowTileBackground
                ? new SolidColorBrush(isLight ? Color.FromArgb(35, 0, 0, 0) : Color.FromArgb(28, 255, 255, 255))
                : System.Windows.Media.Brushes.Transparent,
            BorderThickness = new Thickness(_folder.ShowTileBackground ? 1 : 0),
            Child = img
        };

        var label = new TextBlock
        {
            Text = item.Name,
            Foreground = textBrush,
            FontSize = 11.5,
            Margin = new Thickness(2, 6, 2, 0),
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = TileWidth - 10
        };

        var stack = new StackPanel
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        stack.Children.Add(iconContainer);
        stack.Children.Add(label);

        var scale = new ScaleTransform(1.0, 1.0);
        var visualTile = new Border
        {
            CornerRadius = new CornerRadius(16),
            Background = normalBg,
            RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
            RenderTransform = scale,
            IsHitTestVisible = false,
            Child = stack
        };

        var tile = new Border
        {
            Width = TileWidth,
            Height = TileHeight,
            Background = System.Windows.Media.Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = $"{item.Name}\n{item.TargetPath}",
            Child = visualTile
        };

        var menu = new ContextMenu();
        var runMi = new MenuItem { Header = "Запустить" };
        runMi.Click += (_, _) =>
        {
            AppLauncher.Launch(item.TargetPath, item.Arguments);
            SafeClose();
        };

        var promoteMi = new MenuItem { Header = "Переместить в начало (большая иконка)" };
        promoteMi.Click += (_, _) =>
        {
            _folder.Items.Remove(item);
            _folder.Items.Insert(0, item);
            _app.SaveConfig();
            _ownerFolderWindow.ApplyVisualsAndLayout();
            ApplyStyleAndRender();
        };

        var removeMi = new MenuItem { Header = "Убрать из папки" };
        removeMi.Click += (_, _) =>
        {
            _folder.Items.Remove(item);
            _app.SaveConfig();
            _ownerFolderWindow.ApplyVisualsAndLayout();
            ApplyStyleAndRender();
        };

        menu.Items.Add(runMi);
        menu.Items.Add(promoteMi);
        menu.Items.Add(new Separator());
        menu.Items.Add(removeMi);
        ThemeMenuHelper.ApplyFolderTheme(menu, _folder);
        tile.ContextMenu = menu;

        tile.MouseEnter += (_, _) =>
        {
            visualTile.Background = hoverBg;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.05, TimeSpan.FromMilliseconds(110)));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.05, TimeSpan.FromMilliseconds(110)));
        };
        tile.MouseLeave += (_, _) =>
        {
            visualTile.Background = normalBg;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(110)));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(110)));
        };
        tile.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            AppLauncher.Launch(item.TargetPath, item.Arguments);
            SafeClose();
        };

        return tile;
    }

    private void AddButton_Click(object sender, RoutedEventArgs e)
    {
        _suppressDeactivateClose = true;
        try
        {
            _ownerFolderWindow.PromptAddItem();
            ComputeBounds();
            ApplyStyleAndRender();
            UpdateClip();
            Activate();
        }
        finally
        {
            _suppressDeactivateClose = false;
        }
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        SafeClose();
        _app.OpenFolderSettings(_ownerFolderWindow);
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => SafeClose();

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            SafeClose();
        }
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        if (!_suppressDeactivateClose)
        {
            SafeClose();
        }
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop)
            ? System.Windows.DragDropEffects.Copy
            : System.Windows.DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop) &&
            e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            _ownerFolderWindow.AddPaths(files);
            ComputeBounds();
            ApplyStyleAndRender();
            UpdateClip();
        }
        e.Handled = true;
    }

    private bool _closing;
    private void SafeClose()
    {
        if (_closing) return;
        _closing = true;
        IsHitTestVisible = false;

        // Start restoring the collapsed folder immediately in parallel with the collapse morph
        _ownerFolderWindow.AnimateExpandedState(isExpanding: false);

        ClipHost.CacheMode = new BitmapCache { EnableClearType = true, RenderAtScale = 1.0 };

        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var dur = TimeSpan.FromMilliseconds(165);

        var sx = new DoubleAnimation(0.80, dur) { EasingFunction = ease };
        var sy = new DoubleAnimation(0.80, dur) { EasingFunction = ease };
        var tx = new DoubleAnimation(_originOffsetX, dur) { EasingFunction = ease };
        var ty = new DoubleAnimation(_originOffsetY, dur) { EasingFunction = ease };
        var op = new DoubleAnimation(0.0, dur) { EasingFunction = ease };

        Timeline.SetDesiredFrameRate(sx, 120);
        Timeline.SetDesiredFrameRate(sy, 120);
        Timeline.SetDesiredFrameRate(tx, 120);
        Timeline.SetDesiredFrameRate(ty, 120);
        Timeline.SetDesiredFrameRate(op, 120);

        op.Completed += (_, _) =>
        {
            try { Close(); } catch { }
        };

        PopupScale.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
        PopupScale.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
        PopupTranslate.BeginAnimation(TranslateTransform.XProperty, tx);
        PopupTranslate.BeginAnimation(TranslateTransform.YProperty, ty);
        BeginAnimation(OpacityProperty, op);
    }
}
