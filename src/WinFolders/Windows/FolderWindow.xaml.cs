using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WinFolders.Models;
using WinFolders.Native;
using WinFolders.Services;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using DragEventArgs = System.Windows.DragEventArgs;
using Image = System.Windows.Controls.Image;
using Orientation = System.Windows.Controls.Orientation;

namespace WinFolders.Windows;

public partial class FolderWindow : Window
{
    public FolderModel Folder { get; }
    private readonly App _app;
    private ExpandedFolderWindow? _expandedWindow;
    private LiveBackdropCapturer? _capturer;
    private GridSnapPreviewWindow? _snapGhost;
    private bool _hasCapturedGlassFrame;
    private bool _isLiquidGlassPaused;
    private bool _isDragging;
    public bool IsDraggingWindow => _isDragging;
    public bool IsLiquidGlassPaused => _isLiquidGlassPaused;
    public bool UsesLiquidGlass => Folder.LiquidGlassEnabled && !Folder.MaterialYouStyle;
    private bool _isApplyingLayout;
    private bool _layoutQueued;
    private string? _lastMenuThemeHex;
    private bool _mouseDownOnBackground;
    private bool _didDrag;
    private System.Windows.Point _mouseDownPoint;

    public FolderWindow(FolderModel folder, App app)
    {
        InitializeComponent();
        Folder = folder;
        _app = app;

        Left = folder.Left;
        Top = folder.Top;

        SourceInitialized += OnSourceInitialized;
        Loaded += (_, _) => ApplyVisualsAndLayout();
        LocationChanged += OnLocationChanged;
        Closed += (_, _) => StopLiquidGlass();

        BuildContextMenu();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        if (Math.Abs(oldDpi.DpiScaleX - newDpi.DpiScaleX) > 0.001 ||
            Math.Abs(oldDpi.DpiScaleY - newDpi.DpiScaleY) > 0.001)
        {
            QueueLayoutRefresh();
        }
    }

    private void QueueLayoutRefresh()
    {
        if (_layoutQueued) return;
        _layoutQueued = true;
        Dispatcher.BeginInvoke(() =>
        {
            _layoutQueued = false;
            if (IsLoaded) ApplyVisualsAndLayout();
        }, DispatcherPriority.Background);
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        DesktopWindowHelper.AttachToDesktopLayer(this);
        ShellDropHelper.EnableLegacyFileDrop(this, files => AddPaths(files));
    }

    private void OnLocationChanged(object? sender, EventArgs e)
    {
        if (!_isDragging || !IsLoaded) return;

        if (_app.Config.SnapToWindowsGrid && _snapGhost != null)
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            var metrics = DesktopGridHelper.GetMetricsForPoint(Left + Width / 2.0, Top + Height / 2.0, dpi);
            var (snappedLeft, snappedTop) = DesktopGridHelper.SnapPositionToGrid(Left, Top, Width, Height, metrics);
            _snapGhost.UpdateTarget(snappedLeft, snappedTop, Width, Height, Folder.CornerRadius);
        }

        // Capture immediately on every physical move event during DragMove() so refracted objects
        // behind the glass track pixel-for-pixel with zero lag.
        if (Folder.LiquidGlassEnabled && !_isLiquidGlassPaused)
        {
            CaptureLiquidGlassFrame();
        }
    }

    public void RefreshLocalization()
    {
        DropOverlayText.Text = LocalizationService.T("+ Добавить в папку", "+ Add to folder");
        BuildContextMenu();
        ApplyVisualsAndLayout();
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _app.IsOverlayMode)
        {
            _app.SetOverlayMode(false);
            e.Handled = true;
        }
    }

    private void BuildContextMenu()
    {
        var menu = new ContextMenu();

        var settingsItem = new MenuItem { Header = LocalizationService.T("Настройки папки...", "Folder settings...") };
        settingsItem.Click += (_, _) => _app.OpenFolderSettings(this);

        var appSettingsItem = new MenuItem { Header = LocalizationService.T("Настройки WinFolders...", "WinFolders settings...") };
        appSettingsItem.Click += (_, _) => _app.OpenAppSettings();

        var newFolderItem = new MenuItem { Header = LocalizationService.T("+ Создать новую папку", "+ Create new folder") };
        newFolderItem.Click += (_, _) => _app.CreateNewFolderNear(this);

        var addItem = new MenuItem { Header = LocalizationService.T("Добавить приложение...", "Add app...") };
        addItem.Click += (_, _) => PromptAddItem();

        var expandItem = new MenuItem { Header = LocalizationService.T("Развернуть папку", "Expand folder") };
        expandItem.Click += (_, _) => OpenExpanded();

        var m3Item = new MenuItem
        {
            Header = "Material You (Material 3)",
            IsCheckable = true,
            IsChecked = Folder.MaterialYouStyle
        };
        m3Item.Click += (_, _) =>
        {
            Folder.MaterialYouStyle = m3Item.IsChecked;
            _app.SaveConfig();
            ApplyVisualsAndLayout();
            _app.NotifyFolderStyleChanged(Folder.Id);
        };

        var snapItem = new MenuItem
        {
            Header = LocalizationService.T("Выравнивать по сетке Windows", "Snap to Windows grid"),
            IsCheckable = true,
            IsChecked = _app.Config.SnapToWindowsGrid
        };
        snapItem.Click += (_, _) => _app.SetSnapToWindowsGrid(snapItem.IsChecked);

        var lockItem = new MenuItem
        {
            Header = LocalizationService.T("Закрепить позиции папок", "Lock folder positions"),
            IsCheckable = true,
            IsChecked = _app.Config.LockPositions
        };
        lockItem.Click += (_, _) => _app.SetLockPositions(lockItem.IsChecked);

        var deleteItem = new MenuItem { Header = LocalizationService.T("Удалить папку", "Delete folder") };
        deleteItem.Click += (_, _) =>
        {
            if (ThemedDialog.Confirm(
                LocalizationService.T("Удалить папку?", "Delete folder?"),
                LocalizationService.T(
                    $"Папка «{Folder.Name}» будет убрана с рабочего стола. Сами установленные приложения останутся на ПК.",
                    $"Folder \"{Folder.Name}\" will be removed from the desktop. Your installed apps will remain untouched."),
                LocalizationService.T("Удалить", "Delete"),
                LocalizationService.T("Отмена", "Cancel"),
                danger: true))
            {
                _app.DeleteFolder(this);
            }
        };

        menu.Opened += (_, _) =>
        {
            m3Item.IsChecked = Folder.MaterialYouStyle;
            lockItem.IsChecked = _app.Config.LockPositions;
            snapItem.IsChecked = _app.Config.SnapToWindowsGrid;
        };

        menu.Items.Add(settingsItem);
        menu.Items.Add(appSettingsItem);
        menu.Items.Add(newFolderItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(addItem);
        menu.Items.Add(expandItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(m3Item);
        menu.Items.Add(snapItem);
        menu.Items.Add(lockItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(deleteItem);

        ThemeMenuHelper.ApplyFolderTheme(menu, Folder);
        RootBorder.ContextMenu = menu;
    }

    public void EnsureOnVisibleMonitor()
    {
        if (DesktopWindowHelper.EnsureInsideVisibleScreen(this))
        {
            Folder.Left = Math.Round(Left);
            Folder.Top = Math.Round(Top);
            _app.SaveConfig();
            CaptureLiquidGlassFrame();
        }
    }

    public void ApplyVisualsAndLayout()
    {
        if (_isApplyingLayout) return;
        _isApplyingLayout = true;
        try
        {
            double targetW = Folder.ComputedWidth;
            double targetH = Folder.ComputedHeight;

            if (_app.Config.SnapToWindowsGrid && IsLoaded)
            {
                var dpi = VisualTreeHelper.GetDpi(this);
                var metrics = DesktopGridHelper.GetMetricsForPoint(Left + targetW / 2.0, Top + targetH / 2.0, dpi);
                var (snappedLeft, snappedTop) = DesktopGridHelper.SnapPositionToGrid(Left, Top, targetW, targetH, metrics);

                Left = snappedLeft;
                Top = snappedTop;
                Folder.Left = snappedLeft;
                Folder.Top = snappedTop;
            }

            Width = targetW;
            Height = targetH;

            double maxRadius = Math.Min(targetW, targetH) / 2.0;
            double effectiveRadius = Math.Clamp(Folder.CornerRadius, 0, maxRadius);

            var baseColor = Folder.ParseBackgroundColor();
            double opacity = Math.Clamp(Folder.BackgroundOpacity, 0.0, 1.0);
            byte bgAlpha = (byte)Math.Round(opacity * 255);
            byte effectiveAlpha = Math.Max((byte)1, bgAlpha);

            RootBorder.CornerRadius = new CornerRadius(effectiveRadius);
            DropOverlay.CornerRadius = new CornerRadius(effectiveRadius);

            bool isLight = Folder.IsLightTheme();
            bool isM3 = Folder.MaterialYouStyle;
            UpdateLiquidGlassState(targetW, targetH, effectiveRadius, baseColor, opacity, isLight);

            if (isM3)
            {
                // Material You uses a rich, velvety matte surface container (never a hollow transparent wireframe),
                // while gently honoring the transparency slider above 88%..100% range.
                var m3 = Folder.GetMaterialPalette();
                double m3Opacity = 0.88 + opacity * 0.12;
                byte m3Alpha = (byte)Math.Round(Math.Clamp(m3Opacity, 0.88, 1.0) * 255);
                var m3Bg = new SolidColorBrush(Color.FromArgb(m3Alpha, m3.SurfaceContainer.R, m3.SurfaceContainer.G, m3.SurfaceContainer.B));
                m3Bg.Freeze();
                RootBorder.Background = m3Bg;

                var m3Border = new SolidColorBrush(m3.OutlineVariant);
                m3Border.Freeze();
                RootBorder.BorderThickness = new Thickness(1.25);
                RootBorder.BorderBrush = m3Border;
            }
            else if (Folder.LiquidGlassEnabled && _hasCapturedGlassFrame)
            {
                var hitOnly = new SolidColorBrush(Color.FromArgb(1, baseColor.R, baseColor.G, baseColor.B));
                hitOnly.Freeze();
                RootBorder.Background = hitOnly;
                RootBorder.BorderThickness = new Thickness(0);
            }
            else
            {
                var bgBrush = new SolidColorBrush(Color.FromArgb(effectiveAlpha, baseColor.R, baseColor.G, baseColor.B));
                bgBrush.Freeze();
                RootBorder.Background = bgBrush;

                byte borderAlpha = Folder.ShowRimAndBorder
                    ? (byte)Math.Round((isLight ? 140 : 52) * Math.Max(0.14, opacity))
                    : (byte)0;
                RootBorder.BorderThickness = new Thickness(Folder.ShowRimAndBorder ? 1 : 0);
                var borderBrush = new SolidColorBrush(Color.FromArgb(borderAlpha, 255, 255, 255));
                borderBrush.Freeze();
                RootBorder.BorderBrush = borderBrush;
            }

            TitleText.Visibility = Folder.ShowFolderTitle ? Visibility.Visible : Visibility.Collapsed;
            TitleText.Text = Folder.Name;
            var titleBrush = isM3
                ? new SolidColorBrush(Folder.GetMaterialPalette().OnSurface)
                : new SolidColorBrush(isLight
                    ? Color.FromArgb(230, 15, 23, 42)
                    : Color.FromArgb(235, 255, 255, 255));
            titleBrush.Freeze();
            TitleText.Foreground = titleBrush;

            string menuThemeKey = $"{Folder.BackgroundHex}|{(isM3 ? "m3" : "glass")}";
            if (RootBorder.ContextMenu != null &&
                !RootBorder.ContextMenu.IsOpen &&
                !string.Equals(_lastMenuThemeHex, menuThemeKey, StringComparison.OrdinalIgnoreCase))
            {
                _lastMenuThemeHex = menuThemeKey;
                ThemeMenuHelper.ApplyFolderTheme(RootBorder.ContextMenu, Folder);
            }

            RenderGrid();
        }
        finally
        {
            _isApplyingLayout = false;
        }
    }

    private void UpdateLiquidGlassState(
        double width,
        double height,
        double cornerRadius,
        Color baseColor,
        double opacity,
        bool isLight)
    {
        if (!UsesLiquidGlass)
        {
            StopLiquidGlass();
            return;
        }

        GlassShader.Dimensions = new System.Windows.Media.Media3D.Point4D(width, height, cornerRadius, 0);
        GlassShader.TintColor = new System.Windows.Media.Media3D.Point4D(
            baseColor.R / 255.0,
            baseColor.G / 255.0,
            baseColor.B / 255.0,
            opacity);

        double refraction = Math.Clamp(Folder.LiquidGlassRefraction, 0.0, 45.0);
        double blur = Math.Clamp(Folder.LiquidGlassBlur, 0.5, 8.0);
        double dispersion = refraction * 0.11;
        double baseRim = Math.Clamp(Folder.LiquidGlassRim, 0.0, 1.5);
        double rimStrength = Folder.ShowRimAndBorder ? (isLight ? baseRim * 0.72 : baseRim) : baseRim * 0.28;
        GlassShader.OpticalParams = new System.Windows.Media.Media3D.Point4D(refraction, blur, dispersion, rimStrength);

        if (!IsLoaded) return;

        LiveBackdropCapturer.SetExcludeFromCapture(this, true);
        _capturer ??= new LiveBackdropCapturer();

        if (!_hasCapturedGlassFrame && !_isLiquidGlassPaused)
        {
            Dispatcher.BeginInvoke(CaptureLiquidGlassFrame, DispatcherPriority.Render);
        }
    }

    public void SetLiquidGlassPaused(bool paused)
    {
        if (_isLiquidGlassPaused == paused) return;
        _isLiquidGlassPaused = paused;

        if (!paused && UsesLiquidGlass && IsLoaded)
        {
            CaptureLiquidGlassFrame();
        }
    }

    /// <summary>
    /// Called by App's single shared Liquid Glass timer across all folders.
    /// </summary>
    public void OnSharedLiquidGlassTick()
    {
        if (_isLiquidGlassPaused || !UsesLiquidGlass) return;
        CaptureLiquidGlassFrame();
    }

    public void CaptureLiquidGlassFrame()
    {
        if (!UsesLiquidGlass || _capturer == null || !IsVisible) return;

        if (_capturer.CaptureBehindWindow(this) && _capturer.Bitmap != null)
        {
            if (!ReferenceEquals(LiquidGlassLayer.Source, _capturer.Bitmap))
            {
                LiquidGlassLayer.Source = _capturer.Bitmap;
            }

            if (!_hasCapturedGlassFrame)
            {
                _hasCapturedGlassFrame = true;
                LiquidGlassLayer.Visibility = Visibility.Visible;
                var baseColor = Folder.ParseBackgroundColor();
                var hitOnly = new SolidColorBrush(Color.FromArgb(1, baseColor.R, baseColor.G, baseColor.B));
                hitOnly.Freeze();
                RootBorder.Background = hitOnly;
                RootBorder.BorderThickness = new Thickness(0);
            }
        }
    }

    private void StopLiquidGlass()
    {
        _capturer?.Dispose();
        _capturer = null;
        _hasCapturedGlassFrame = false;
        _isLiquidGlassPaused = false;

        LiquidGlassLayer.Visibility = Visibility.Collapsed;
        LiquidGlassLayer.Source = null;

        LiveBackdropCapturer.SetExcludeFromCapture(this, false);
    }

    private void RenderGrid()
    {
        int cols = Math.Clamp(Folder.Columns, 1, 8);
        int rows = Math.Clamp(Folder.Rows, 1, 8);

        ItemsGrid.Margin = new Thickness(Folder.Padding);

        if (ItemsGrid.ColumnDefinitions.Count != cols || ItemsGrid.RowDefinitions.Count != rows)
        {
            if (ItemsGrid.RowDefinitions.IsReadOnly || ItemsGrid.ColumnDefinitions.IsReadOnly)
            {
                QueueLayoutRefresh();
                return;
            }

            ItemsGrid.ColumnDefinitions.Clear();
            ItemsGrid.RowDefinitions.Clear();
            for (int c = 0; c < cols; c++)
                ItemsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int r = 0; r < rows; r++)
                ItemsGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        }

        ItemsGrid.Children.Clear();

        int capacity = cols * rows;
        bool isLight = Folder.IsLightTheme();

        if (Folder.Items.Count == 0)
        {
            var emptyBtn = CreateEmptyPlaceholder(isLight);
            Grid.SetColumnSpan(emptyBtn, cols);
            Grid.SetRowSpan(emptyBtn, rows);
            ItemsGrid.Children.Add(emptyBtn);
            return;
        }

        bool needsMiniCluster = Folder.Items.Count > capacity;
        int largeCount = needsMiniCluster ? capacity - 1 : Math.Min(Folder.Items.Count, capacity);
        double halfGap = Folder.CellSpacing / 2.0;

        for (int i = 0; i < largeCount; i++)
        {
            int r = i / cols;
            int c = i % cols;
            var item = Folder.Items[i];
            var tile = CreateLargeTile(item, isLight);
            tile.Margin = ComputeCellMargin(r, c, rows, cols, halfGap);
            Grid.SetRow(tile, r);
            Grid.SetColumn(tile, c);
            ItemsGrid.Children.Add(tile);
        }

        if (needsMiniCluster)
        {
            var miniItems = Folder.Items.Skip(largeCount).Take(4).ToList();
            var cluster = CreateMiniClusterTile(miniItems, isLight);
            cluster.Margin = ComputeCellMargin(rows - 1, cols - 1, rows, cols, halfGap);
            Grid.SetRow(cluster, rows - 1);
            Grid.SetColumn(cluster, cols - 1);
            ItemsGrid.Children.Add(cluster);
        }
    }

    private static Thickness ComputeCellMargin(int r, int c, int rows, int cols, double halfGap) =>
        new(
            c == 0 ? 0 : halfGap,
            r == 0 ? 0 : halfGap,
            c == cols - 1 ? 0 : halfGap,
            r == rows - 1 ? 0 : halfGap);

    private Border CreateEmptyPlaceholder(bool isLight)
    {
        bool isM3 = Folder.MaterialYouStyle;
        var m3 = Folder.GetMaterialPalette();
        double outerMax = Math.Min(Width, Height) / 2.0;
        double effectiveOuter = Math.Clamp(Folder.CornerRadius, 0, outerMax);
        double innerRadius = Math.Max(10, effectiveOuter - Folder.Padding);

        var border = new Border
        {
            CornerRadius = new CornerRadius(innerRadius),
            AllowDrop = true,
            Background = isM3
                ? new SolidColorBrush(m3.SurfaceContainerHigh)
                : new SolidColorBrush(isLight ? Color.FromArgb(18, 0, 0, 0) : Color.FromArgb(18, 255, 255, 255)),
            BorderBrush = isM3
                ? System.Windows.Media.Brushes.Transparent
                : new SolidColorBrush(isLight ? Color.FromArgb(45, 0, 0, 0) : Color.FromArgb(35, 255, 255, 255)),
            BorderThickness = new Thickness(isM3 ? 0 : 1),
            Cursor = Cursors.Hand,
            Child = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                IsHitTestVisible = false,
                Children =
                {
                    new TextBlock
                    {
                        Text = "+",
                        FontSize = 26,
                        FontWeight = FontWeights.Light,
                        HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                        Foreground = isM3
                            ? new SolidColorBrush(m3.OnSurface)
                            : new SolidColorBrush(isLight ? Color.FromArgb(175, 15, 23, 42) : Color.FromArgb(185, 255, 255, 255))
                    },
                    new TextBlock
                    {
                        Text = LocalizationService.T("Перетащите ярлыки", "Drag shortcuts here"),
                        FontSize = 11.5,
                        Margin = new Thickness(6, 3, 6, 0),
                        TextAlignment = TextAlignment.Center,
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = isM3
                            ? new SolidColorBrush(Color.FromArgb(200, m3.OnSurface.R, m3.OnSurface.G, m3.OnSurface.B))
                            : new SolidColorBrush(isLight ? Color.FromArgb(145, 15, 23, 42) : Color.FromArgb(150, 255, 255, 255))
                    }
                }
            }
        };

        if (isM3)
        {
            var hoverBg = new SolidColorBrush(m3.TileHover);
            var normalBg = new SolidColorBrush(m3.SurfaceContainerHigh);
            hoverBg.Freeze();
            normalBg.Freeze();
            border.MouseEnter += (_, _) => border.Background = hoverBg;
            border.MouseLeave += (_, _) => border.Background = normalBg;
        }

        border.MouseLeftButtonDown += (_, e) =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Alt && !_app.Config.LockPositions)
            {
                BeginSafeDrag();
                e.Handled = true;
            }
        };

        border.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            PromptAddItem();
        };

        return border;
    }

    private double ComputeSquareTileSize()
    {
        int cols = Math.Max(1, Folder.Columns);
        int rows = Math.Max(1, Folder.Rows);
        double titleReserve = Folder.ShowFolderTitle ? 24 : 0;
        double availW = Math.Max(40, Width - Folder.Padding * 2 - Math.Max(0, cols - 1) * Folder.CellSpacing);
        double availH = Math.Max(40, Height - titleReserve - Folder.Padding * 2 - Math.Max(0, rows - 1) * Folder.CellSpacing);
        return Math.Max(36, Math.Floor(Math.Min(availW / cols, availH / rows)));
    }

    private double ComputeConcentricTileRadius(double tileSide)
    {
        double outerMax = Math.Min(Width, Height) / 2.0;
        double effectiveOuter = Math.Clamp(Folder.CornerRadius, 0, outerMax);
        bool isStrip = Folder.Rows == 1 || Folder.Columns == 1;
        if (isStrip)
        {
            double concentric = Math.Max(8.0, effectiveOuter - Folder.Padding);
            return Math.Clamp(concentric, 8.0, tileSide * 0.44);
        }
        return Math.Clamp(tileSide * 0.24, 10, 24);
    }

    private Color GetMonochromeTint(bool isLight) =>
        Folder.MaterialYouStyle
            ? Folder.GetMaterialPalette().OnSurface
            : (isLight ? Color.FromRgb(24, 24, 28) : Color.FromRgb(236, 238, 242));

    private Border CreateLargeTile(ShortcutItem item, bool isLight)
    {
        double tileSide = ComputeSquareTileSize();
        double tileRadius = ComputeConcentricTileRadius(tileSide);
        var normalBrush = BuildTileBrush(isLight, hovered: false);
        var hoverBrush = BuildTileBrush(isLight, hovered: true);
        bool isStrip = Folder.Rows == 1 || Folder.Columns == 1;
        bool useMono = Folder.MonochromeIcons;
        var (monoTint, monoShadow, _) = Folder.GetIconPalette();

        bool isSymbolGlyph = BuiltInIcons.IsBuiltIn(item.CustomIconPath) ||
                             (useMono && string.IsNullOrWhiteSpace(item.CustomIconPath) &&
                              BuiltInIcons.ResolveMaterialSymbolForTarget(item.TargetPath) != null);

        double iconMargin = isSymbolGlyph
            ? Math.Max(10, tileSide * 0.25)
            : Math.Max(7, tileSide * 0.16);

        bool harmonize = string.IsNullOrWhiteSpace(Folder.IconColorMode) ||
                         Folder.IconColorMode.Equals("auto", StringComparison.OrdinalIgnoreCase);
        var iconSrc = IconExtractor.GetIcon(item.TargetPath, item.CustomIconPath, 256, useMono, monoTint, monoShadow, harmonize);
        var img = new Image
        {
            Source = iconSrc,
            Stretch = Stretch.Uniform,
            Margin = new Thickness(iconMargin),
            IsHitTestVisible = false
        };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

        // Give non-symbol square artwork soft rounded corners so it blends cleanly inside squircle tiles
        if (!isSymbolGlyph)
        {
            double drawSide = Math.Max(12, tileSide - iconMargin * 2);
            double clipRadius = Math.Clamp(drawSide * 0.22, 6, 14);
            img.Clip = new RectangleGeometry(new Rect(0, 0, drawSide, drawSide), clipRadius, clipRadius);
        }

        bool showInnerBorder = Folder.ShowTileBackground && !Folder.MaterialYouStyle && !(useMono && isStrip);
        var scale = new ScaleTransform(1.0, 1.0);
        var visualBorder = new Border
        {
            CornerRadius = new CornerRadius(tileRadius),
            Background = normalBrush,
            BorderBrush = showInnerBorder
                ? new SolidColorBrush(isLight ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(26, 255, 255, 255))
                : System.Windows.Media.Brushes.Transparent,
            BorderThickness = new Thickness(showInnerBorder ? 1 : 0),
            RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
            RenderTransform = scale,
            IsHitTestVisible = false,
            Child = img
        };

        var hitWrapper = new Border
        {
            Width = tileSide,
            Height = tileSide,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Background = System.Windows.Media.Brushes.Transparent,
            Cursor = Cursors.Hand,
            AllowDrop = true,
            ToolTip = item.Name,
            Child = visualBorder
        };

        var tileMenu = new ContextMenu();
        var runMi = new MenuItem { Header = LocalizationService.T($"Запустить «{item.Name}»", $"Launch \"{item.Name}\"") };
        runMi.Click += (_, _) =>
        {
            AppLauncher.Launch(item.TargetPath, item.Arguments);
            _app.SetOverlayMode(false);
        };
        var editMi = new MenuItem { Header = LocalizationService.T("Изменить ярлык...", "Edit shortcut...") };
        editMi.Click += (_, _) =>
        {
            var dlg = new EditItemWindow(item);
            dlg.ShowDialog();
            if (dlg.Saved)
            {
                _app.SaveConfig();
                ApplyVisualsAndLayout();
            }
        };
        var expandMi = new MenuItem { Header = LocalizationService.T("Развернуть папку", "Expand folder") };
        expandMi.Click += (_, _) => OpenExpanded();
        var removeMi = new MenuItem { Header = LocalizationService.T("Убрать из папки", "Remove from folder") };
        removeMi.Click += (_, _) => _app.RemoveItemWithUndo(this, item);
        var settingsMi = new MenuItem { Header = LocalizationService.T("Настройки папки...", "Folder settings...") };
        settingsMi.Click += (_, _) => _app.OpenFolderSettings(this);
        var newFolderMi = new MenuItem { Header = LocalizationService.T("+ Создать новую папку", "+ Create new folder") };
        newFolderMi.Click += (_, _) => _app.CreateNewFolderNear(this);

        tileMenu.Items.Add(runMi);
        tileMenu.Items.Add(editMi);
        tileMenu.Items.Add(expandMi);
        tileMenu.Items.Add(new Separator());
        tileMenu.Items.Add(removeMi);
        tileMenu.Items.Add(settingsMi);
        tileMenu.Items.Add(newFolderMi);
        ThemeMenuHelper.ApplyFolderTheme(tileMenu, Folder);
        hitWrapper.ContextMenu = tileMenu;

        var dropHighlight = new SolidColorBrush(Color.FromArgb(75, 59, 130, 246));
        dropHighlight.Freeze();

        System.Windows.Point tileDragStart = default;
        bool tilePressed = false;
        bool tileDragged = false;

        hitWrapper.MouseEnter += (_, _) =>
        {
            visualBorder.Background = hoverBrush;
            AnimateScale(scale, 1.05, 120);
        };
        hitWrapper.MouseLeave += (_, _) =>
        {
            visualBorder.Background = normalBrush;
            AnimateScale(scale, 1.0, 120);
        };

        hitWrapper.MouseLeftButtonDown += (_, e) =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Alt && !_app.Config.LockPositions)
            {
                BeginSafeDrag();
                e.Handled = true;
                return;
            }
            tilePressed = true;
            tileDragged = false;
            tileDragStart = e.GetPosition(hitWrapper);
            AnimateScale(scale, 0.94, 70);
            e.Handled = true;
        };

        hitWrapper.MouseMove += (_, e) =>
        {
            if (!tilePressed || e.LeftButton != MouseButtonState.Pressed) return;
            var pos = e.GetPosition(hitWrapper);
            if (Math.Abs(pos.X - tileDragStart.X) >= 7 || Math.Abs(pos.Y - tileDragStart.Y) >= 7)
            {
                tilePressed = false;
                tileDragged = true;
                AnimateScale(scale, 1.0, 90);
                var data = new System.Windows.DataObject(ExpandedFolderWindow.DragItemFormat, $"{Folder.Id}|{item.Id}");
                DragDrop.DoDragDrop(hitWrapper, data, System.Windows.DragDropEffects.Move);
            }
        };

        hitWrapper.MouseLeftButtonUp += (_, e) =>
        {
            bool shouldLaunch = tilePressed && !tileDragged;
            tilePressed = false;
            tileDragged = false;
            AnimateScale(scale, hitWrapper.IsMouseOver ? 1.05 : 1.0, 90);
            e.Handled = true;
            if (shouldLaunch)
            {
                AppLauncher.Launch(item.TargetPath, item.Arguments);
                _app.SetOverlayMode(false);
            }
        };

        // Reorder by dropping another tile from the same folder onto this large tile
        hitWrapper.DragOver += (_, e) =>
        {
            if (e.Data.GetDataPresent(ExpandedFolderWindow.DragItemFormat) &&
                e.Data.GetData(ExpandedFolderWindow.DragItemFormat) is string p &&
                p.StartsWith(Folder.Id + "|", StringComparison.Ordinal))
            {
                e.Effects = System.Windows.DragDropEffects.Move;
                visualBorder.Background = dropHighlight;
                e.Handled = true;
            }
        };
        hitWrapper.DragLeave += (_, _) => visualBorder.Background = normalBrush;
        hitWrapper.Drop += (_, e) =>
        {
            visualBorder.Background = normalBrush;
            if (e.Data.GetDataPresent(ExpandedFolderWindow.DragItemFormat) &&
                e.Data.GetData(ExpandedFolderWindow.DragItemFormat) is string payload)
            {
                var parts = payload.Split('|');
                if (parts.Length == 2 && parts[0] == Folder.Id)
                {
                    var draggedItem = Folder.Items.FirstOrDefault(x => x.Id == parts[1]);
                    int targetIdx = Folder.Items.IndexOf(item);
                    if (draggedItem != null && draggedItem != item && targetIdx >= 0)
                    {
                        Folder.Items.Remove(draggedItem);
                        Folder.Items.Insert(targetIdx, draggedItem);
                        _app.SaveConfig();
                        ApplyVisualsAndLayout();
                    }
                    e.Handled = true;
                }
            }
        };

        return hitWrapper;
    }

    private Border CreateMiniClusterTile(List<ShortcutItem> miniItems, bool isLight)
    {
        double tileSide = ComputeSquareTileSize();
        double tileRadius = ComputeConcentricTileRadius(tileSide);
        var normalBrush = BuildTileBrush(isLight, hovered: false);
        var hoverBrush = BuildTileBrush(isLight, hovered: true);
        bool useMono = Folder.MonochromeIcons;
        var (monoTint, monoShadow, _) = Folder.GetIconPalette();

        var subGrid = new Grid
        {
            Margin = new Thickness(Math.Max(5, tileSide * 0.08)),
            IsHitTestVisible = false
        };
        subGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        subGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        subGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        subGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        double miniRadius = Math.Clamp(tileSide * 0.09, 5, 10);
        for (int i = 0; i < Math.Min(4, miniItems.Count); i++)
        {
            var item = miniItems[i];
            bool harmonize = string.IsNullOrWhiteSpace(Folder.IconColorMode) ||
                             Folder.IconColorMode.Equals("auto", StringComparison.OrdinalIgnoreCase);
            var miniImg = new Image
            {
                Source = IconExtractor.GetIcon(item.TargetPath, item.CustomIconPath, 64, useMono, monoTint, monoShadow, harmonize),
                Stretch = Stretch.Uniform,
                Margin = new Thickness(2.5),
                IsHitTestVisible = false
            };
            RenderOptions.SetBitmapScalingMode(miniImg, BitmapScalingMode.HighQuality);

            var miniTile = new Border
            {
                CornerRadius = new CornerRadius(miniRadius),
                Margin = new Thickness(2),
                IsHitTestVisible = false,
                Background = Folder.ShowTileBackground
                    ? new SolidColorBrush(isLight ? Color.FromArgb(26, 0, 0, 0) : Color.FromArgb(50, 0, 0, 0))
                    : System.Windows.Media.Brushes.Transparent,
                Child = miniImg
            };

            Grid.SetRow(miniTile, i / 2);
            Grid.SetColumn(miniTile, i % 2);
            subGrid.Children.Add(miniTile);
        }

        var scale = new ScaleTransform(1.0, 1.0);
        var visualContainer = new Border
        {
            CornerRadius = new CornerRadius(tileRadius),
            Background = normalBrush,
            BorderBrush = Folder.ShowTileBackground
                ? new SolidColorBrush(isLight ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(26, 255, 255, 255))
                : System.Windows.Media.Brushes.Transparent,
            BorderThickness = new Thickness(Folder.ShowTileBackground ? 1 : 0),
            RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
            RenderTransform = scale,
            IsHitTestVisible = false,
            Child = subGrid
        };

        var hitWrapper = new Border
        {
            Width = tileSide,
            Height = tileSide,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Background = System.Windows.Media.Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = LocalizationService.T(
                $"Развернуть папку «{Folder.Name}» ({Folder.Items.Count})",
                $"Expand \"{Folder.Name}\" ({Folder.Items.Count})"),
            Child = visualContainer
        };

        hitWrapper.MouseEnter += (_, _) =>
        {
            visualContainer.Background = hoverBrush;
            AnimateScale(scale, 1.05, 120);
        };
        hitWrapper.MouseLeave += (_, _) =>
        {
            visualContainer.Background = normalBrush;
            AnimateScale(scale, 1.0, 120);
        };
        hitWrapper.MouseLeftButtonDown += (_, e) =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Alt && !_app.Config.LockPositions)
            {
                BeginSafeDrag();
                e.Handled = true;
                return;
            }
            AnimateScale(scale, 0.94, 70);
            e.Handled = true;
        };
        hitWrapper.MouseLeftButtonUp += (_, e) =>
        {
            AnimateScale(scale, hitWrapper.IsMouseOver ? 1.05 : 1.0, 90);
            e.Handled = true;
            OpenExpanded();
        };

        return hitWrapper;
    }

    private SolidColorBrush BuildTileBrush(bool isLight, bool hovered)
    {
        var (_, _, needsLightTile) = Folder.GetIconPalette();
        if (Folder.MonochromeIcons && needsLightTile)
        {
            var lightChip = hovered
                ? Color.FromRgb(242, 244, 248)
                : Color.FromRgb(220, 224, 231);
            var chipBrush = new SolidColorBrush(lightChip);
            chipBrush.Freeze();
            return chipBrush;
        }

        if (Folder.MaterialYouStyle)
        {
            var m3 = Folder.GetMaterialPalette();
            if (!Folder.ShowTileBackground && !hovered)
                return System.Windows.Media.Brushes.Transparent;
            var c = hovered ? m3.TileHover : m3.SurfaceContainerHigh;
            var m3Brush = new SolidColorBrush(c);
            m3Brush.Freeze();
            return m3Brush;
        }

        if (!Folder.ShowTileBackground)
        {
            if (!hovered) return System.Windows.Media.Brushes.Transparent;
            var b = new SolidColorBrush(isLight ? Color.FromArgb(26, 0, 0, 0) : Color.FromArgb(28, 255, 255, 255));
            b.Freeze();
            return b;
        }

        double op = Math.Clamp(Folder.TileOpacity + (hovered ? 0.10 : 0.0), 0.0, 0.95);
        byte alpha = (byte)Math.Round(op * 255);
        var brush = isLight
            ? new SolidColorBrush(Color.FromArgb(alpha, 15, 23, 42))
            : new SolidColorBrush(Color.FromArgb(alpha, 255, 255, 255));
        brush.Freeze();
        return brush;
    }

    private static void AnimateScale(ScaleTransform transform, double to, int durationMs)
    {
        var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(durationMs))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        transform.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        transform.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
    }

    public void OpenExpanded()
    {
        if (_expandedWindow != null && _expandedWindow.IsVisible)
        {
            _expandedWindow.Activate();
            return;
        }

        AnimateExpandedState(isExpanding: true);
        _expandedWindow = new ExpandedFolderWindow(this, _app);
        _expandedWindow.Closed += (_, _) =>
        {
            _expandedWindow = null;
            AnimateExpandedState(isExpanding: false);
        };
        _expandedWindow.Show();
        _expandedWindow.Activate();
    }

    public void AnimateExpandedState(bool isExpanding)
    {
        var dur = TimeSpan.FromMilliseconds(isExpanding ? 200 : 180);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        double targetScale = isExpanding ? 0.94 : 1.0;
        double targetOpacity = isExpanding ? 0.25 : 1.0;

        var sx = new DoubleAnimation(targetScale, dur) { EasingFunction = ease };
        var sy = new DoubleAnimation(targetScale, dur) { EasingFunction = ease };
        var op = new DoubleAnimation(targetOpacity, dur) { EasingFunction = ease };
        Timeline.SetDesiredFrameRate(sx, 120);
        Timeline.SetDesiredFrameRate(sy, 120);
        Timeline.SetDesiredFrameRate(op, 120);

        FolderMorphScale.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
        FolderMorphScale.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
        WindowAnimRoot.BeginAnimation(OpacityProperty, op);
    }

    public void PromptAddItem()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = LocalizationService.T("Выберите приложение или ярлык", "Choose an app or shortcut"),
            Filter = LocalizationService.T(
                "Приложения и ярлыки (*.exe;*.lnk;*.url;*.bat;*.cmd)|*.exe;*.lnk;*.url;*.bat;*.cmd|Все файлы (*.*)|*.*",
                "Apps & shortcuts (*.exe;*.lnk;*.url;*.bat;*.cmd)|*.exe;*.lnk;*.url;*.bat;*.cmd|All files (*.*)|*.*"),
            Multiselect = true,
            DereferenceLinks = false
        };

        if (dialog.ShowDialog() == true)
        {
            AddPaths(dialog.FileNames);
        }
    }

    public int AddPaths(IEnumerable<string> paths)
    {
        int added = 0;
        int duplicates = 0;

        foreach (string rawPath in paths)
        {
            if (string.IsNullOrWhiteSpace(rawPath)) continue;
            string normalized = AppLauncher.NormalizeTargetPath(rawPath);

            // Prevent exact duplicate shortcuts inside the same folder
            if (Folder.Items.Any(x => string.Equals(x.TargetPath, normalized, StringComparison.OrdinalIgnoreCase)))
            {
                duplicates++;
                continue;
            }

            Folder.Items.Add(new ShortcutItem
            {
                Name = AppLauncher.GetFriendlyName(normalized),
                TargetPath = normalized
            });
            added++;
        }

        if (added > 0)
        {
            _app.SaveConfig();
            ApplyVisualsAndLayout();
        }
        else if (duplicates > 0)
        {
            ToastNotificationWindow.ShowToast(LocalizationService.T("Это приложение уже есть в папке", "This app is already in the folder"));
        }

        return added;
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;

        _mouseDownOnBackground = true;
        _didDrag = false;
        _mouseDownPoint = e.GetPosition(this);
    }

    private void Window_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_mouseDownOnBackground || _didDrag || e.LeftButton != MouseButtonState.Pressed)
            return;

        if (_app.Config.LockPositions)
            return;

        var current = e.GetPosition(this);
        if (Math.Abs(current.X - _mouseDownPoint.X) >= SystemParameters.MinimumHorizontalDragDistance ||
            Math.Abs(current.Y - _mouseDownPoint.Y) >= SystemParameters.MinimumVerticalDragDistance)
        {
            _didDrag = true;
            _mouseDownOnBackground = false;
            BeginSafeDrag();
        }
    }

    private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_mouseDownOnBackground) return;
        _mouseDownOnBackground = false;

        if (!_didDrag && e.ChangedButton == MouseButton.Left)
        {
            OpenExpanded();
        }
        _didDrag = false;
    }

    private void BeginSafeDrag()
    {
        _isDragging = true;
        if (_app.Config.SnapToWindowsGrid)
        {
            _snapGhost = new GridSnapPreviewWindow();
            var dpi = VisualTreeHelper.GetDpi(this);
            var metrics = DesktopGridHelper.GetMetricsForPoint(Left + Width / 2.0, Top + Height / 2.0, dpi);
            var (sl, st) = DesktopGridHelper.SnapPositionToGrid(Left, Top, Width, Height, metrics);
            _snapGhost.UpdateTarget(sl, st, Width, Height, Folder.CornerRadius);
        }

        try
        {
            DragMove();
        }
        catch { }
        finally
        {
            _isDragging = false;
            if (_snapGhost != null)
            {
                try { _snapGhost.Close(); } catch { }
                _snapGhost = null;
            }

            if (_app.Config.SnapToWindowsGrid)
            {
                var dpi = VisualTreeHelper.GetDpi(this);
                var metrics = DesktopGridHelper.GetMetricsForPoint(Left + Width / 2.0, Top + Height / 2.0, dpi);
                var (snappedLeft, snappedTop) = DesktopGridHelper.SnapPositionToGrid(Left, Top, Width, Height, metrics);
                Left = snappedLeft;
                Top = snappedTop;
            }

            Folder.Left = Math.Round(Left);
            Folder.Top = Math.Round(Top);
            _app.SaveConfig();
            CaptureLiquidGlassFrame();
        }
    }

    private static string? TryExtractDroppedUrl(System.Windows.IDataObject data)
    {
        if (data.GetDataPresent("UniformResourceLocatorW"))
        {
            if (data.GetData("UniformResourceLocatorW") is System.IO.MemoryStream ms)
            {
                string raw = System.Text.Encoding.Unicode.GetString(ms.ToArray()).TrimEnd('\0').Trim();
                if (IsValidWebUrl(raw)) return raw;
            }
        }
        if (data.GetDataPresent(System.Windows.DataFormats.UnicodeText) &&
            data.GetData(System.Windows.DataFormats.UnicodeText) is string txt)
        {
            string trimmed = txt.Trim();
            if (IsValidWebUrl(trimmed)) return trimmed;
        }
        if (data.GetDataPresent(System.Windows.DataFormats.Text) &&
            data.GetData(System.Windows.DataFormats.Text) is string ascii)
        {
            string trimmed = ascii.Trim();
            if (IsValidWebUrl(trimmed)) return trimmed;
        }
        return null;
    }

    private static bool IsValidWebUrl(string s) =>
        (s.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
         s.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) &&
        !s.Contains('\n') && !s.Contains('\r') &&
        Uri.TryCreate(s, UriKind.Absolute, out _);

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop) ||
            TryExtractDroppedUrl(e.Data) != null)
        {
            e.Effects = System.Windows.DragDropEffects.Copy;
            DropOverlay.Visibility = Visibility.Visible;
        }
        else if (e.Data.GetDataPresent(ExpandedFolderWindow.DragItemFormat))
        {
            e.Effects = System.Windows.DragDropEffects.Move;
            DropOverlay.Visibility = Visibility.Visible;
        }
        else
        {
            e.Effects = System.Windows.DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void Window_DragLeave(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] files && files.Length > 0)
            {
                AddPaths(files);
            }
        }
        else if (TryExtractDroppedUrl(e.Data) is string url)
        {
            AddPaths([url]);
        }
        else if (e.Data.GetDataPresent(ExpandedFolderWindow.DragItemFormat) &&
                 e.Data.GetData(ExpandedFolderWindow.DragItemFormat) is string payload)
        {
            var parts = payload.Split('|');
            if (parts.Length == 2 && parts[0] != Folder.Id)
            {
                _app.MoveItemBetweenFolders(parts[0], parts[1], this);
            }
        }
        e.Handled = true;
    }
}
