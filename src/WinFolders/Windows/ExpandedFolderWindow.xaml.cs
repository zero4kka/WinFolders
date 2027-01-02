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
    public const string DragItemFormat = "WinFolders.ShortcutTransfer";

    private readonly FolderWindow _ownerFolderWindow;
    private readonly FolderModel _folder;
    private readonly App _app;
    private LiveBackdropCapturer? _liveCapturer;
    private bool _liveCaptureReady;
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

        RenderOptions.SetBitmapScalingMode(LiquidGlassBackdrop, BitmapScalingMode.HighQuality);

        SourceInitialized += (_, _) =>
        {
            DesktopWindowHelper.HideFromAltTab(this);
            if (_folder.LiquidGlassEnabled && !_folder.MaterialYouStyle)
            {
                LiveBackdropCapturer.SetExcludeFromCapture(this, true);
                _liveCapturer = new LiveBackdropCapturer();
                _app.RegisterExpandedWindow(this);
            }
        };
        SizeChanged += (_, _) => UpdateClip();
        Loaded += OnLoaded;
        Closed += (_, _) =>
        {
            _liveCaptureReady = false;
            _app.UnregisterExpandedWindow(this);
            _liveCapturer?.Dispose();
            _liveCapturer = null;
        };

        ComputeBounds();
        CaptureBackdropBeforeShow();
        ApplyStyleAndRender();
    }

    public void OnSharedLiquidGlassTick()
    {
        if (!_liveCaptureReady || _closing || !_folder.LiquidGlassEnabled || _folder.MaterialYouStyle || _liveCapturer == null || !IsVisible)
            return;

        if (_liveCapturer.CaptureBehindWindow(this, insetDip: 2) && _liveCapturer.Bitmap != null)
        {
            if (!ReferenceEquals(LiquidGlassBackdrop.Source, _liveCapturer.Bitmap))
            {
                LiquidGlassBackdrop.Source = _liveCapturer.Bitmap;
            }
            if (LiquidGlassBackdrop.Visibility != Visibility.Visible)
            {
                LiquidGlassBackdrop.Visibility = Visibility.Visible;
            }
        }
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

        double popupCenterX = Left + Width / 2.0;
        double popupCenterY = Top + Height / 2.0;
        _originOffsetX = Math.Clamp((centerX - popupCenterX) * 0.45, -120, 120);
        _originOffsetY = Math.Clamp((centerY - popupCenterY) * 0.45, -120, 120);
    }

    private void CaptureBackdropBeforeShow()
    {
        if (_folder.MaterialYouStyle)
        {
            BackdropCanvas.Visibility = Visibility.Collapsed;
            LiquidGlassBackdrop.Visibility = Visibility.Collapsed;
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(_ownerFolderWindow);

        if (_folder.LiquidGlassEnabled)
        {
            // Capture exact screen region for true GPU HLSL Liquid Glass in expanded view too
            BackdropCanvas.Visibility = Visibility.Collapsed;
            var live = DesktopBackdropService.CaptureLiveBackdrop(Left + 2, Top + 2, Math.Max(1, Width - 4), Math.Max(1, Height - 4), dpi, marginDip: 0);
            if (live != null)
            {
                LiquidGlassBackdrop.Source = live;
                LiquidGlassBackdrop.Visibility = Visibility.Visible;
                return;
            }
        }

        LiquidGlassBackdrop.Visibility = Visibility.Collapsed;
        if (!_folder.ShowRimAndBorder)
        {
            BackdropCanvas.Visibility = Visibility.Collapsed;
            return;
        }

        BackdropCanvas.Visibility = Visibility.Visible;
        Canvas.SetLeft(BackdropImage, -DesktopBackdropService.BlurEdgeMarginDip);
        Canvas.SetTop(BackdropImage, -DesktopBackdropService.BlurEdgeMarginDip);

        var blurredSrc = DesktopBackdropService.CaptureLiveBackdrop(Left, Top, Width, Height, dpi);
        if (blurredSrc != null)
        {
            BackdropImage.Width = Width + DesktopBackdropService.BlurEdgeMarginDip * 2;
            BackdropImage.Height = Height + DesktopBackdropService.BlurEdgeMarginDip * 2;
            BackdropImage.Stretch = Stretch.Fill;
            BackdropImage.Source = blurredSrc;
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateClip();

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
            if (!_closing)
            {
                ClipHost.CacheMode = null;
                _liveCaptureReady = true;
                OnSharedLiquidGlassTick();
            }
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
        if (BackdropCanvas.Visibility == Visibility.Visible)
        {
            BackdropCanvas.Clip = new RectangleGeometry(new Rect(0.5, 0.5, Math.Max(0, w - 1), Math.Max(0, h - 1)), r, r);
        }

        if (LiquidGlassBackdrop.Visibility == Visibility.Visible)
        {
            ExpandedGlassShader.Dimensions = new System.Windows.Media.Media3D.Point4D(w, h, r, 0);
        }
    }

    public void ApplyStyleAndRender()
    {
        bool isLight = _folder.IsLightTheme();
        var baseColor = _folder.ParseBackgroundColor();

        double expandedOpacity = Math.Clamp(_folder.BackgroundOpacity + 0.30, 0.48, 0.92);
        byte alpha = (byte)Math.Round(expandedOpacity * 255);
        double r = Math.Clamp(_folder.CornerRadius, 0, 40);

        RootBorder.CornerRadius = new CornerRadius(r);

        if (_folder.MaterialYouStyle)
        {
            var m3 = _folder.GetMaterialPalette();
            RootBorder.CornerRadius = new CornerRadius(Math.Clamp(_folder.CornerRadius, 16, 36));
            RootBorder.Background = new SolidColorBrush(Color.FromArgb(245, m3.SurfaceContainer.R, m3.SurfaceContainer.G, m3.SurfaceContainer.B));
            RootBorder.BorderThickness = new Thickness(1);
            RootBorder.BorderBrush = new SolidColorBrush(m3.OutlineVariant);
        }
        else if (_folder.LiquidGlassEnabled && LiquidGlassBackdrop.Visibility == Visibility.Visible)
        {
            ExpandedGlassShader.Dimensions = new System.Windows.Media.Media3D.Point4D(Math.Max(1, Width - 4), Math.Max(1, Height - 4), r, 0);
            ExpandedGlassShader.TintColor = new System.Windows.Media.Media3D.Point4D(
                baseColor.R / 255.0,
                baseColor.G / 255.0,
                baseColor.B / 255.0,
                Math.Clamp(_folder.BackgroundOpacity + 0.16, 0.22, 0.85));
            double refraction = Math.Clamp(_folder.LiquidGlassRefraction, 0.0, 45.0);
            double blur = Math.Clamp(_folder.LiquidGlassBlur, 0.5, 8.0);
            double dispersion = refraction * 0.11;
            double baseRim = Math.Clamp(_folder.LiquidGlassRim, 0.0, 1.5);
            double rimStrength = _folder.ShowRimAndBorder ? (isLight ? baseRim * 0.70 : baseRim * 0.96) : baseRim * 0.25;
            ExpandedGlassShader.OpticalParams = new System.Windows.Media.Media3D.Point4D(refraction, blur, dispersion, rimStrength);

            RootBorder.Background = System.Windows.Media.Brushes.Transparent;
            RootBorder.BorderThickness = new Thickness(0);
        }
        else
        {
            RootBorder.Background = new SolidColorBrush(Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B));
            RootBorder.BorderThickness = new Thickness(1);
            RootBorder.BorderBrush = new SolidColorBrush(isLight
                ? Color.FromArgb(160, 255, 255, 255)
                : Color.FromArgb(56, 255, 255, 255));
        }

        var textBrush = new SolidColorBrush(isLight
            ? Color.FromArgb(235, 15, 23, 42)
            : Color.FromArgb(240, 255, 255, 255));
        textBrush.Freeze();

        FolderTitleText.Text = _folder.Name;
        FolderTitleText.Foreground = textBrush;
        AddButton.ToolTip = LocalizationService.T("Добавить приложение или ярлык", "Add app or shortcut");
        SettingsButton.ToolTip = LocalizationService.T("Настройки папки", "Folder settings");
        CloseButton.ToolTip = LocalizationService.T("Закрыть (Esc)", "Close (Esc)");
        RemoveDropZoneText.Text = LocalizationService.T("Перетащите сюда, чтобы убрать", "Drop here to remove");

        StyleHeaderButton(AddButton, isLight);
        StyleHeaderButton(SettingsButton, isLight);
        StyleHeaderButton(CloseButton, isLight);

        ItemsPanel.Children.Clear();
        if (_folder.Items.Count == 0)
        {
            var emptyHint = new TextBlock
            {
                Text = LocalizationService.T("Папка пуста — нажмите «+» или перетащите ярлыки сюда", "Folder is empty — click '+' or drag shortcuts here"),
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
        bool isM3 = _folder.MaterialYouStyle;
        var m3 = _folder.GetMaterialPalette();
        var normalBg = System.Windows.Media.Brushes.Transparent;
        var hoverBg = isM3
            ? new SolidColorBrush(m3.TileHover)
            : new SolidColorBrush(isLight ? Color.FromArgb(26, 0, 0, 0) : Color.FromArgb(32, 255, 255, 255));
        var dropHighlightBg = new SolidColorBrush(Color.FromArgb(72, 59, 130, 246));
        hoverBg.Freeze();
        dropHighlightBg.Freeze();

        var (monoTint, monoShadow, needsLightTile) = _folder.GetIconPalette();
        bool isSymbolGlyph = BuiltInIcons.IsBuiltIn(item.CustomIconPath) ||
                             (_folder.MonochromeIcons && string.IsNullOrWhiteSpace(item.CustomIconPath) &&
                              BuiltInIcons.ResolveMaterialSymbolForTarget(item.TargetPath) != null);
        double imgSide = isSymbolGlyph ? 34 : 44;
        bool harmonize = string.IsNullOrWhiteSpace(_folder.IconColorMode) ||
                         _folder.IconColorMode.Equals("auto", StringComparison.OrdinalIgnoreCase);
        var img = new Image
        {
            Source = IconExtractor.GetIcon(item.TargetPath, item.CustomIconPath, 256, _folder.MonochromeIcons, monoTint, monoShadow, harmonize),
            Width = imgSide,
            Height = imgSide,
            Stretch = Stretch.Uniform,
            IsHitTestVisible = false
        };
        if (!isSymbolGlyph)
        {
            img.Clip = new RectangleGeometry(new Rect(0, 0, imgSide, imgSide), 10, 10);
        }
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

        var iconContainer = new Border
        {
            Width = 60,
            Height = 60,
            CornerRadius = new CornerRadius(isM3 ? 18 : 16),
            IsHitTestVisible = false,
            Background = _folder.ShowTileBackground
                ? (_folder.MonochromeIcons && needsLightTile
                    ? new SolidColorBrush(Color.FromRgb(220, 224, 231))
                    : (isM3
                        ? new SolidColorBrush(m3.SurfaceContainerHigh)
                        : new SolidColorBrush(isLight ? Color.FromArgb(30, 0, 0, 0) : Color.FromArgb(32, 255, 255, 255))))
                : System.Windows.Media.Brushes.Transparent,
            BorderBrush = _folder.ShowTileBackground && !isM3
                ? new SolidColorBrush(isLight ? Color.FromArgb(35, 0, 0, 0) : Color.FromArgb(28, 255, 255, 255))
                : System.Windows.Media.Brushes.Transparent,
            BorderThickness = new Thickness(_folder.ShowTileBackground && !isM3 ? 1 : 0),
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
            MaxWidth = TileWidth - 10,
            IsHitTestVisible = false
        };

        var stack = new StackPanel
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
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
            AllowDrop = true,
            ToolTip = LocalizationService.T(
                $"{item.Name}\n(перетащите для сортировки или в другую папку)",
                $"{item.Name}\n(drag to reorder or move to another folder)"),
            Child = visualTile
        };

        var menu = new ContextMenu();
        var runMi = new MenuItem { Header = LocalizationService.T("Запустить", "Launch") };
        runMi.Click += (_, _) =>
        {
            AppLauncher.Launch(item.TargetPath, item.Arguments);
            _app.SetOverlayMode(false);
            SafeClose();
        };

        var editMi = new MenuItem { Header = LocalizationService.T("Изменить...", "Edit...") };
        editMi.Click += (_, _) =>
        {
            _suppressDeactivateClose = true;
            try
            {
                var dlg = new EditItemWindow(item);
                dlg.ShowDialog();
                if (dlg.Saved)
                {
                    _app.SaveConfig();
                    _ownerFolderWindow.ApplyVisualsAndLayout();
                    ApplyStyleAndRender();
                }
                Activate();
            }
            finally
            {
                _suppressDeactivateClose = false;
            }
        };

        var promoteMi = new MenuItem { Header = LocalizationService.T("Переместить в начало (большая иконка)", "Move to front (large icon)") };
        promoteMi.Click += (_, _) =>
        {
            _folder.Items.Remove(item);
            _folder.Items.Insert(0, item);
            _app.SaveConfig();
            _ownerFolderWindow.ApplyVisualsAndLayout();
            ApplyStyleAndRender();
        };

        var removeMi = new MenuItem { Header = LocalizationService.T("Убрать из папки", "Remove from folder") };
        removeMi.Click += (_, _) => _app.RemoveItemWithUndo(_ownerFolderWindow, item, () => { if (!_closing) ApplyStyleAndRender(); });

        menu.Items.Add(runMi);
        menu.Items.Add(editMi);
        menu.Items.Add(promoteMi);
        menu.Items.Add(new Separator());
        menu.Items.Add(removeMi);
        ThemeMenuHelper.ApplyFolderTheme(menu, _folder);
        tile.ContextMenu = menu;

        // Drag-to-reorder within this folder OR drag to another FolderWindow on desktop
        System.Windows.Point dragStart = default;
        bool mousePressed = false;
        bool dragged = false;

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
        tile.MouseLeftButtonDown += (_, e) =>
        {
            mousePressed = true;
            dragged = false;
            dragStart = e.GetPosition(tile);
            e.Handled = true;
        };
        tile.MouseMove += (_, e) =>
        {
            if (!mousePressed || e.LeftButton != MouseButtonState.Pressed) return;
            var pos = e.GetPosition(tile);
            if (Math.Abs(pos.X - dragStart.X) >= 6 || Math.Abs(pos.Y - dragStart.Y) >= 6)
            {
                mousePressed = false;
                dragged = true;
                _suppressDeactivateClose = true;
                RemoveDropZone.Visibility = Visibility.Visible;
                Height += 38;
                UpdateClip();
                try
                {
                    var data = new System.Windows.DataObject(DragItemFormat, $"{_folder.Id}|{item.Id}");
                    DragDrop.DoDragDrop(tile, data, System.Windows.DragDropEffects.Move);
                }
                finally
                {
                    RemoveDropZone.Visibility = Visibility.Collapsed;
                    ComputeBounds();
                    ApplyStyleAndRender();
                    UpdateClip();
                    _suppressDeactivateClose = false;
                }
            }
        };
        tile.MouseLeftButtonUp += (_, e) =>
        {
            bool shouldLaunch = mousePressed && !dragged;
            mousePressed = false;
            dragged = false;
            e.Handled = true;
            if (shouldLaunch)
            {
                AppLauncher.Launch(item.TargetPath, item.Arguments);
                _app.SetOverlayMode(false);
                SafeClose();
            }
        };

        // Drop target on tile for reordering
        tile.DragOver += (_, e) =>
        {
            if (e.Data.GetDataPresent(DragItemFormat))
            {
                e.Effects = System.Windows.DragDropEffects.Move;
                visualTile.Background = dropHighlightBg;
                e.Handled = true;
            }
        };
        tile.DragLeave += (_, _) => visualTile.Background = normalBg;
        tile.Drop += (_, e) =>
        {
            visualTile.Background = normalBg;
            if (e.Data.GetDataPresent(DragItemFormat) &&
                e.Data.GetData(DragItemFormat) is string payload)
            {
                var parts = payload.Split('|');
                if (parts.Length == 2 && parts[0] == _folder.Id)
                {
                    var draggedItem = _folder.Items.FirstOrDefault(x => x.Id == parts[1]);
                    int targetIdx = _folder.Items.IndexOf(item);
                    if (draggedItem != null && draggedItem != item && targetIdx >= 0)
                    {
                        _folder.Items.Remove(draggedItem);
                        _folder.Items.Insert(targetIdx, draggedItem);
                        _app.SaveConfig();
                        _ownerFolderWindow.ApplyVisualsAndLayout();
                        ApplyStyleAndRender();
                    }
                    e.Handled = true;
                }
            }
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
        if (e.Key == Key.Escape) SafeClose();
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        if (!_suppressDeactivateClose) SafeClose();
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
            e.Effects = System.Windows.DragDropEffects.Copy;
        else if (e.Data.GetDataPresent(DragItemFormat))
            e.Effects = System.Windows.DragDropEffects.Move;
        else
            e.Effects = System.Windows.DragDropEffects.None;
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

    private void RemoveDropZone_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DragItemFormat))
        {
            e.Effects = System.Windows.DragDropEffects.Move;
            RemoveDropZone.Background = new SolidColorBrush(Color.FromArgb(110, 239, 68, 68));
            e.Handled = true;
        }
    }

    private void RemoveDropZone_DragLeave(object sender, DragEventArgs e)
    {
        RemoveDropZone.Background = new SolidColorBrush(Color.FromArgb(50, 239, 68, 68));
    }

    private void RemoveDropZone_Drop(object sender, DragEventArgs e)
    {
        RemoveDropZone.Background = new SolidColorBrush(Color.FromArgb(50, 239, 68, 68));
        if (e.Data.GetDataPresent(DragItemFormat) &&
            e.Data.GetData(DragItemFormat) is string payload)
        {
            var parts = payload.Split('|');
            if (parts.Length == 2 && parts[0] == _folder.Id)
            {
                var target = _folder.Items.FirstOrDefault(x => x.Id == parts[1]);
                if (target != null)
                {
                    _app.RemoveItemWithUndo(_ownerFolderWindow, target, () => { if (!_closing) ApplyStyleAndRender(); });
                }
            }
            e.Handled = true;
        }
    }

    private bool _closing;
    private void SafeClose()
    {
        if (_closing) return;
        _closing = true;
        IsHitTestVisible = false;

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

        op.Completed += (_, _) => { try { Close(); } catch { } };

        PopupScale.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
        PopupScale.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
        PopupTranslate.BeginAnimation(TranslateTransform.XProperty, tx);
        PopupTranslate.BeginAnimation(TranslateTransform.YProperty, ty);
        BeginAnimation(OpacityProperty, op);
    }
}
