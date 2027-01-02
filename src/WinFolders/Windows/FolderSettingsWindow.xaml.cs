using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinFolders.Models;
using WinFolders.Native;
using WinFolders.Services;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;

namespace WinFolders.Windows;

public partial class FolderSettingsWindow : Window
{
    private readonly FolderWindow _folderWindow;
    private readonly FolderModel _folder;
    private readonly App _app;
    private LiveBackdropCapturer? _capturer;
    private bool _hasCapturedGlassFrame;
    private bool _isDragging;
    private bool _isInitializing = true;

    public string FolderId => _folder.Id;
    public bool UsesLiquidGlass => _folder.LiquidGlassEnabled && !_folder.MaterialYouStyle && IsVisible;
    public bool IsDraggingWindow => _isDragging;

    private readonly ObservableCollection<ItemRowViewModel> _itemRows = [];

    private static readonly (string NameRu, string NameEn, string Hex)[] ColorPresets =
    [
        ("Чёрная", "Black", "#16171B"),
        ("Серая", "Gray", "#353840"),
        ("Бежевая", "Beige", "#DFD4C6"),
        ("Шалфей", "Sage", "#C7D3C9"),
        ("Светлая", "Light", "#F5F7FA"),
        ("Синяя", "Blue", "#1A365D"),
        ("Фиолетовая", "Purple", "#3B1C4A"),
        ("Бордовая", "Burgundy", "#4C1D24")
    ];

    public FolderSettingsWindow(FolderWindow folderWindow, App app)
    {
        InitializeComponent();
        _folderWindow = folderWindow;
        _folder = folderWindow.Folder;
        _app = app;

        SourceInitialized += (_, _) => DesktopWindowHelper.HideFromAltTab(this);
        Loaded += OnLoaded;
        SizeChanged += (_, _) => UpdateLiquidGlassGeometry();
        LocationChanged += (_, _) =>
        {
            if (_isDragging && _folder.LiquidGlassEnabled) CaptureGlassFrame();
        };
        Closed += (_, _) => StopLiquidGlass();

        LoadFromFolder();
        ItemsListBox.ItemsSource = _itemRows;
        RefreshItemsList();
        ApplyLocalization();
        ApplyFolderThemeToSettings();
        _isInitializing = false;
    }

    public void ReloadFromModel()
    {
        _isInitializing = true;
        try
        {
            LoadFromFolder();
            ApplyFolderThemeToSettings();
        }
        finally
        {
            _isInitializing = false;
        }
    }

    public void RefreshItemsExternal()
    {
        RefreshItemsList(Math.Min(ItemsListBox.SelectedIndex, _folder.Items.Count - 1));
    }

    public void ApplyLocalization()
    {
        Title = LocalizationService.T("Настройки папки", "Folder Settings");
        StyleGlassBtn.Content = LocalizationService.T("Стекло", "Glass");
        StyleMaterialBtn.Content = "Material You";
        IconColorLabel.Text = LocalizationService.T("Цвет иконок", "Icon color");
        IconAutoBtn.Content = "M3";
        IconAutoBtn.ToolTip = LocalizationService.T(
            "Адаптивная палитра Material You: смягчает все цвета иконок (зелёный → шалфей, синий → ледяной, розовый → пыльная роза)",
            "Adaptive Material You palette: harmonizes every icon hue into soft M3 tones (green → sage, blue → glacier, pink → dusty rose)");
        IconBeigeBtn.Content = LocalizationService.T("Бежев.", "Beige");
        IconBeigeBtn.ToolTip = LocalizationService.T("Бежевый", "Beige");
        IconGrayBtn.Content = LocalizationService.T("Серый", "Gray");
        IconBlackBtn.Content = LocalizationService.T("Чёрный", "Black");
        IconSageBtn.Content = LocalizationService.T("Шалфей", "Sage");
        NameBox.ToolTip = LocalizationService.T("Нажмите, чтобы переименовать папку", "Click to rename folder");
        NewFolderBtn.Content = LocalizationService.T("+ Папка", "+ Folder");
        NewFolderBtn.ToolTip = LocalizationService.T("Создать ещё одну папку на рабочем столе", "Create another desktop folder");
        CloseBtn.ToolTip = LocalizationService.T("Закрыть (Esc)", "Close (Esc)");
        GridLabel.Text = LocalizationService.T("Сетка", "Grid");
        Preset5x1Btn.ToolTip = LocalizationService.T("Горизонтальная док-панель пилюлей", "Horizontal pill dock bar");
        ColorLabel.Text = LocalizationService.T("Цвет", "Color");
        TransparencyLabel.Text = LocalizationService.T("Прозрачность", "Transparency");
        CellSizeLabel.Text = LocalizationService.T("Размер", "Size");
        RadiusLabel.Text = LocalizationService.T("Углы", "Corners");
        ApplyAllBtn.Content = LocalizationService.T("Применить стиль ко всем папкам", "Apply style to all folders");
        SnapLabel.Text = LocalizationService.T("Выравнивание по сетке Windows", "Snap to Windows grid");
        LiquidGlassLabel.ToolTip = LocalizationService.T(
            "Оптическое преломление и размытие фона (скрывает окно со скриншотов пока включено)",
            "Optical glass refraction and blur (hides window from screenshots while enabled)");
        RefractionLabel.Text = LocalizationService.T("Преломление", "Refraction");
        BlurLabel.Text = LocalizationService.T("Размытие", "Blur");
        RimLabel.Text = LocalizationService.T("Блик стекла", "Rim glow");
        FpsLabel.Text = LocalizationService.T("Частота FPS", "Refresh FPS");
        PauseFullscreenLabel.Text = LocalizationService.T("Пауза Liquid Glass на весь экран", "Pause Liquid Glass in fullscreen");
        PauseFullscreenLabel.ToolTip = LocalizationService.T(
            "Автоматически останавливает Liquid Glass при запуске игр, видео или окон на весь экран",
            "Automatically pauses Liquid Glass during fullscreen games, videos, or maximized apps");
        GlassLabel.Text = LocalizationService.T("Блик и рамка стекла", "Glass rim & border");
        TilesLabel.Text = LocalizationService.T("Подложки под иконками", "Icon tile backgrounds");
        MonochromeLabel.Text = LocalizationService.T("Монохромные иконки", "Monochrome icons");
        MonochromeLabel.ToolTip = LocalizationService.T(
            "Делает иконки минималистичными белыми или тёмными под цвет папки",
            "Turns icons into minimal white or dark glyphs matching the folder theme");
        ShowTitleLabel.Text = LocalizationService.T("Название на виджете", "Show folder title");
        ItemsLabel.Text = LocalizationService.T("Приложения", "Apps");
        AddFileBtn.Content = LocalizationService.T("+ Файл", "+ App");
        AddDirBtn.Content = LocalizationService.T("+ Папка", "+ Folder");
        EditItemBtn.ToolTip = LocalizationService.T("Изменить имя и иконку выбранного элемента", "Edit selected item name & icon");
        UpBtn.ToolTip = LocalizationService.T("Выше (сделать большой иконкой)", "Move up");
        DownBtn.ToolTip = LocalizationService.T("Ниже", "Move down");
        RemoveBtn.ToolTip = LocalizationService.T("Удалить выбранное", "Remove selected");
        BuildSwatches();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        PositionNextToFolder();
        UpdateLiquidGlassState();
        _app.UpdateSharedLiquidGlassTimer();
    }

    public void OnSharedLiquidGlassTick()
    {
        if (!_folder.LiquidGlassEnabled || !IsVisible) return;
        CaptureGlassFrame();
    }

    private void UpdateLiquidGlassState()
    {
        if (!_folder.LiquidGlassEnabled || _folder.MaterialYouStyle)
        {
            StopLiquidGlass();
            return;
        }

        UpdateLiquidGlassGeometry();

        if (!IsLoaded) return;

        LiveBackdropCapturer.SetExcludeFromCapture(this, true);
        _capturer ??= new LiveBackdropCapturer();

        if (!_hasCapturedGlassFrame)
        {
            Dispatcher.BeginInvoke(CaptureGlassFrame, System.Windows.Threading.DispatcherPriority.Render);
        }
        _app.UpdateSharedLiquidGlassTimer();
    }

    private void UpdateLiquidGlassGeometry()
    {
        double w = ActualWidth > 0 ? ActualWidth : Width;
        double h = ActualHeight > 0 ? ActualHeight : Height;
        if (w <= 0 || h <= 0) return;

        bool isLight = _folder.IsLightTheme();
        var baseColor = _folder.ParseBackgroundColor();
        double r = Math.Clamp(_folder.CornerRadius, 12, 28);

        SettingsGlassShader.Dimensions = new System.Windows.Media.Media3D.Point4D(w, h, r, 0);
        // Keep a tasteful tint floor so settings labels and controls stay crisp over bright wallpapers
        double tintOpacity = Math.Clamp(_folder.BackgroundOpacity + 0.34, 0.56, 0.88);
        SettingsGlassShader.TintColor = new System.Windows.Media.Media3D.Point4D(
            baseColor.R / 255.0,
            baseColor.G / 255.0,
            baseColor.B / 255.0,
            tintOpacity);

        double refraction = Math.Clamp(_folder.LiquidGlassRefraction, 0.0, 45.0);
        double blur = Math.Clamp(_folder.LiquidGlassBlur, 0.5, 8.0);
        double dispersion = refraction * 0.11;
        double baseRim = Math.Clamp(_folder.LiquidGlassRim, 0.0, 1.5);
        double rimStrength = _folder.ShowRimAndBorder ? (isLight ? baseRim * 0.72 : baseRim) : baseRim * 0.28;
        SettingsGlassShader.OpticalParams = new System.Windows.Media.Media3D.Point4D(refraction, blur, dispersion, rimStrength);
    }

    private void CaptureGlassFrame()
    {
        if (!_folder.LiquidGlassEnabled || _capturer == null || !IsVisible) return;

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
                var baseColor = _folder.ParseBackgroundColor();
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
        LiquidGlassLayer.Visibility = Visibility.Collapsed;
        LiquidGlassLayer.Source = null;
        LiveBackdropCapturer.SetExcludeFromCapture(this, false);
        _app.UpdateSharedLiquidGlassTimer();
    }

    private void PositionNextToFolder()
    {
        var dpi = VisualTreeHelper.GetDpi(_folderWindow);
        double centerX = _folderWindow.Left + _folderWindow.Width / 2.0;
        double centerY = _folderWindow.Top + _folderWindow.Height / 2.0;
        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(
            (int)(centerX * dpi.DpiScaleX),
            (int)(centerY * dpi.DpiScaleY)));

        double workLeft = screen.WorkingArea.Left / dpi.DpiScaleX;
        double workTop = screen.WorkingArea.Top / dpi.DpiScaleY;
        double workRight = screen.WorkingArea.Right / dpi.DpiScaleX;
        double workBottom = screen.WorkingArea.Bottom / dpi.DpiScaleY;

        double targetLeft = _folderWindow.Left + _folderWindow.Width + 14;
        if (targetLeft + ActualWidth > workRight - 10)
        {
            targetLeft = _folderWindow.Left - ActualWidth - 14;
        }

        Left = Math.Clamp(targetLeft, workLeft + 10, Math.Max(workLeft + 10, workRight - ActualWidth - 10));
        Top = Math.Clamp(_folderWindow.Top, workTop + 10, Math.Max(workTop + 10, workBottom - ActualHeight - 10));
    }

    private void ApplyFolderThemeToSettings()
    {
        bool isLight = _folder.IsLightTheme();
        bool isM3 = _folder.MaterialYouStyle;
        var baseColor = _folder.ParseBackgroundColor();
        var m3 = _folder.GetMaterialPalette();

        double r = Math.Clamp(_folder.CornerRadius, 12, 28);
        RootBorder.CornerRadius = new CornerRadius(r);
        UpdateLiquidGlassState();

        if (isM3)
        {
            RootBorder.Background = new SolidColorBrush(Color.FromArgb(245, m3.SurfaceContainer.R, m3.SurfaceContainer.G, m3.SurfaceContainer.B));
            RootBorder.BorderThickness = new Thickness(1);
            RootBorder.BorderBrush = new SolidColorBrush(m3.OutlineVariant);
        }
        else if (_folder.LiquidGlassEnabled && _hasCapturedGlassFrame)
        {
            var hitOnly = new SolidColorBrush(Color.FromArgb(1, baseColor.R, baseColor.G, baseColor.B));
            hitOnly.Freeze();
            RootBorder.Background = hitOnly;
            RootBorder.BorderThickness = new Thickness(0);
        }
        else
        {
            // Truly translucent settings card in the exact color of the folder (legible yet sleek over live wallpaper)
            double panelOpacity = Math.Clamp(0.84 + (_folder.BackgroundOpacity - 0.30) * 0.14, 0.78, 0.94);
            byte alpha = (byte)Math.Round(panelOpacity * 255);
            RootBorder.Background = new SolidColorBrush(Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B));
            RootBorder.BorderThickness = new Thickness(1);
            RootBorder.BorderBrush = new SolidColorBrush(isLight
                ? Color.FromArgb(145, 255, 255, 255)
                : Color.FromArgb(50, 255, 255, 255));
        }

        StyleSwitcherTrack.Background = isM3
            ? new SolidColorBrush(m3.SurfaceContainerHigh)
            : new SolidColorBrush(isLight ? Color.FromArgb(22, 15, 23, 42) : Color.FromArgb(26, 255, 255, 255));

        StyleMinimalButton(StyleGlassBtn, isLight, accent: !isM3, m3Palette: isM3 ? m3 : null, radius: 10);
        StyleMinimalButton(StyleMaterialBtn, isLight, accent: isM3, m3Palette: isM3 ? m3 : null, radius: 10);

        GlassModeSection.Visibility = isM3 ? Visibility.Collapsed : Visibility.Visible;
        IconColorBar.Visibility = _folder.MonochromeIcons ? Visibility.Visible : Visibility.Collapsed;
        HighlightIconColorButtons(isLight, isM3 ? m3 : null);

        var primaryText = isM3
            ? new SolidColorBrush(m3.OnSurface)
            : new SolidColorBrush(isLight ? Color.FromRgb(15, 23, 42) : Color.FromRgb(243, 244, 246));
        var secondaryText = new SolidColorBrush(isLight ? Color.FromArgb(195, 30, 41, 59) : Color.FromArgb(208, 226, 232, 240));
        var dividerBrush = new SolidColorBrush(isLight ? Color.FromArgb(32, 15, 23, 42) : Color.FromArgb(30, 255, 255, 255));

        NameBox.Foreground = primaryText;
        NameBox.CaretBrush = primaryText;
        NameBox.BorderBrush = dividerBrush;

        TextBlock[] labels =
        [
            GridLabel, ColorLabel, TransparencyLabel, CellSizeLabel, RadiusLabel,
            SnapLabel, LiquidGlassLabel, RefractionLabel, RefractionValText,
            BlurLabel, BlurValText, RimLabel, RimValText,
            FpsLabel, FpsValText, PauseFullscreenLabel, GlassLabel, TilesLabel, MonochromeLabel, IconColorLabel, ShowTitleLabel, ItemsLabel,
            ColsValText, RowsValText, CrossText, TransparencyValText, CellSizeValText, RadiusValText
        ];
        foreach (var tb in labels) tb.Foreground = secondaryText;
        ColsValText.Foreground = primaryText;
        RowsValText.Foreground = primaryText;

        Divider1.Background = dividerBrush;
        Divider2.Background = dividerBrush;

        ListContainer.Background = isM3
            ? new SolidColorBrush(m3.SurfaceContainerHigh)
            : new SolidColorBrush(isLight ? Color.FromArgb(22, 0, 0, 0) : Color.FromArgb(38, 0, 0, 0));
        ListContainer.BorderBrush = isM3 ? new SolidColorBrush(m3.OutlineVariant) : dividerBrush;
        ItemsListBox.Foreground = primaryText;

        System.Windows.Controls.Button[] buttons =
        [
            NewFolderBtn, CloseBtn, Preset2Btn, Preset3Btn, Preset5x1Btn,
            ColMinusBtn, ColPlusBtn, RowMinusBtn, RowPlusBtn, ApplyAllBtn,
            AddFileBtn, AddDirBtn, EditItemBtn, UpBtn, DownBtn, RemoveBtn
        ];
        foreach (var b in buttons) StyleMinimalButton(b, isLight, accent: b == NewFolderBtn, m3Palette: isM3 ? m3 : null, radius: isM3 ? 11 : 8);
    }

    private static void StyleMinimalButton(
        System.Windows.Controls.Button btn,
        bool isLight,
        bool accent = false,
        MaterialPalette? m3Palette = null,
        double radius = 8)
    {
        SolidColorBrush normalBg;
        SolidColorBrush hoverBg;
        SolidColorBrush fg;

        if (m3Palette is { } m3)
        {
            if (accent)
            {
                normalBg = new SolidColorBrush(m3.Accent);
                hoverBg = new SolidColorBrush(Color.FromArgb(230, m3.Accent.R, m3.Accent.G, m3.Accent.B));
                fg = new SolidColorBrush(isLight ? Colors.White : Color.FromRgb(18, 22, 32));
            }
            else
            {
                normalBg = new SolidColorBrush(m3.SurfaceContainerHigh);
                hoverBg = new SolidColorBrush(m3.TileHover);
                fg = new SolidColorBrush(m3.OnSurface);
            }
        }
        else
        {
            normalBg = accent
                ? new SolidColorBrush(Color.FromArgb(225, 37, 99, 235))
                : new SolidColorBrush(isLight ? Color.FromArgb(26, 15, 23, 42) : Color.FromArgb(28, 255, 255, 255));
            hoverBg = accent
                ? new SolidColorBrush(Color.FromArgb(250, 59, 130, 246))
                : new SolidColorBrush(isLight ? Color.FromArgb(46, 15, 23, 42) : Color.FromArgb(52, 255, 255, 255));
            fg = accent
                ? System.Windows.Media.Brushes.White
                : new SolidColorBrush(isLight ? Color.FromRgb(15, 23, 42) : Color.FromRgb(243, 244, 246));
        }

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

    private void BuildSwatches()
    {
        SwatchesPanel.Children.Clear();
        foreach (var (nameRu, nameEn, hex) in ColorPresets)
        {
            var color = (Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
            var btn = new System.Windows.Controls.Button
            {
                Width = 22,
                Height = 22,
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = LocalizationService.T(nameRu, nameEn),
                Cursor = Cursors.Hand
            };

            var template = new ControlTemplate(typeof(System.Windows.Controls.Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
            bd.SetValue(Border.BackgroundProperty, new SolidColorBrush(color));
            bd.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(145, 255, 255, 255)));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1.5));
            template.VisualTree = bd;
            btn.Template = template;

            btn.Click += (_, _) => ApplyColorHex(hex);
            SwatchesPanel.Children.Add(btn);
        }

        var customBtn = new System.Windows.Controls.Button
        {
            Content = "+",
            Width = 22,
            Height = 22,
            FontSize = 13,
            FontWeight = FontWeights.Bold,
            ToolTip = LocalizationService.T("Свой цвет...", "Custom color..."),
            Cursor = Cursors.Hand
        };
        var customTemplate = new ControlTemplate(typeof(System.Windows.Controls.Button));
        var cbd = new FrameworkElementFactory(typeof(Border));
        cbd.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
        cbd.SetValue(Border.BackgroundProperty, new LinearGradientBrush(
            Color.FromRgb(239, 68, 68),
            Color.FromRgb(59, 130, 246),
            45));
        cbd.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(180, 255, 255, 255)));
        cbd.SetValue(Border.BorderThicknessProperty, new Thickness(1.2));
        var ccp = new FrameworkElementFactory(typeof(ContentPresenter));
        ccp.SetValue(FrameworkElement.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
        ccp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        cbd.AppendChild(ccp);
        customTemplate.VisualTree = cbd;
        customBtn.Foreground = System.Windows.Media.Brushes.White;
        customBtn.Template = customTemplate;
        customBtn.Click += PickColor_Click;

        SwatchesPanel.Children.Add(customBtn);
    }

    private void LoadFromFolder()
    {
        NameBox.Text = _folder.Name;
        ShowTitleCheck.IsChecked = _folder.ShowFolderTitle;
        SnapGridCheck.IsChecked = _app.Config.SnapToWindowsGrid;
        LiquidGlassCheck.IsChecked = _folder.LiquidGlassEnabled;
        RefractionSlider.Value = Math.Clamp(_folder.LiquidGlassRefraction, 0.0, 45.0);
        BlurSlider.Value = Math.Clamp(_folder.LiquidGlassBlur, 0.5, 8.0);
        RimSlider.Value = Math.Round(Math.Clamp(_folder.LiquidGlassRim, 0.0, 1.5) * 100.0);
        FpsSlider.Value = Math.Clamp(_app.Config.LiquidGlassFps, 15, 120);
        PauseFullscreenCheck.IsChecked = _app.Config.PauseLiquidGlassInFullscreen;
        LiquidGlassOptionsPanel.Visibility = _folder.LiquidGlassEnabled ? Visibility.Visible : Visibility.Collapsed;
        BlurCheck.IsChecked = _folder.ShowRimAndBorder;
        TileBgCheck.IsChecked = _folder.ShowTileBackground;
        MonochromeCheck.IsChecked = _folder.MonochromeIcons;

        // Transparency (0% = solid opaque, 100% = fully see-through)
        TransparencySlider.Value = Math.Round((1.0 - Math.Clamp(_folder.BackgroundOpacity, 0.0, 1.0)) * 100.0);
        CellSizeSlider.Value = _folder.CellSize;
        RadiusSlider.Value = _folder.CornerRadius;

        UpdateLabels();
    }

    private void UpdateLabels()
    {
        ColsValText.Text = _folder.Columns.ToString();
        RowsValText.Text = _folder.Rows.ToString();
        TransparencyValText.Text = $"{(int)TransparencySlider.Value}%";
        CellSizeValText.Text = $"{(int)CellSizeSlider.Value}";
        RadiusValText.Text = $"{(int)RadiusSlider.Value}";
        RefractionValText.Text = $"{(int)Math.Round(RefractionSlider.Value)}";
        BlurValText.Text = $"{BlurSlider.Value:F1}";
        RimValText.Text = $"{(int)Math.Round(RimSlider.Value)}%";
        FpsValText.Text = $"{(int)Math.Round(FpsSlider.Value)} FPS";
    }

    private void SyncToFolderAndSave()
    {
        if (_isInitializing) return;

        _folder.Name = string.IsNullOrWhiteSpace(NameBox.Text) ? LocalizationService.T("Папка", "Folder") : NameBox.Text.Trim();
        _folder.ShowFolderTitle = ShowTitleCheck.IsChecked == true;
        _folder.CellSize = CellSizeSlider.Value;
        _folder.CornerRadius = RadiusSlider.Value;
        // Convert Transparency (0..100%) -> BackgroundOpacity (1.0..0.0)
        _folder.BackgroundOpacity = Math.Clamp(1.0 - (TransparencySlider.Value / 100.0), 0.0, 1.0);
        _folder.LiquidGlassEnabled = LiquidGlassCheck.IsChecked == true;
        _folder.LiquidGlassRefraction = Math.Clamp(RefractionSlider.Value, 0.0, 45.0);
        _folder.LiquidGlassBlur = Math.Clamp(BlurSlider.Value, 0.5, 8.0);
        _folder.LiquidGlassRim = Math.Clamp(RimSlider.Value / 100.0, 0.0, 1.5);
        LiquidGlassOptionsPanel.Visibility = _folder.LiquidGlassEnabled ? Visibility.Visible : Visibility.Collapsed;
        _folder.ShowRimAndBorder = BlurCheck.IsChecked == true;
        _folder.ShowTileBackground = TileBgCheck.IsChecked == true;
        bool monoChanged = _folder.MonochromeIcons != (MonochromeCheck.IsChecked == true);
        _folder.MonochromeIcons = MonochromeCheck.IsChecked == true;

        UpdateLabels();
        _folderWindow.ApplyVisualsAndLayout();
        ApplyFolderThemeToSettings();
        if (monoChanged) RefreshItemsList(ItemsListBox.SelectedIndex);
        _app.SaveConfig();
    }

    private void ApplyColorHex(string hex)
    {
        try
        {
            if (System.Windows.Media.ColorConverter.ConvertFromString(hex) is Color c)
            {
                _folder.BackgroundHex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
                _folderWindow.ApplyVisualsAndLayout();
                ApplyFolderThemeToSettings();
                _app.SaveConfig();
            }
        }
        catch { }
    }

    private void RefreshItemsList(int selectIndex = -1)
    {
        _itemRows.Clear();
        foreach (var item in _folder.Items)
        {
            _itemRows.Add(new ItemRowViewModel(item, _folder));
        }
        if (selectIndex >= 0 && selectIndex < _itemRows.Count)
        {
            ItemsListBox.SelectedIndex = selectIndex;
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && e.OriginalSource is not System.Windows.Controls.TextBox)
        {
            _isDragging = true;
            try { DragMove(); }
            catch { }
            finally
            {
                _isDragging = false;
                if (_folder.LiquidGlassEnabled) CaptureGlassFrame();
            }
        }
    }

    private void StyleGlass_Click(object sender, RoutedEventArgs e)
    {
        if (!_folder.MaterialYouStyle) return;
        _folder.MaterialYouStyle = false;
        _folderWindow.ApplyVisualsAndLayout();
        ApplyFolderThemeToSettings();
        RefreshItemsList(ItemsListBox.SelectedIndex);
        _app.SaveConfig();
    }

    private void StyleMaterial_Click(object sender, RoutedEventArgs e)
    {
        if (_folder.MaterialYouStyle) return;
        _folder.MaterialYouStyle = true;
        _folderWindow.ApplyVisualsAndLayout();
        ApplyFolderThemeToSettings();
        RefreshItemsList(ItemsListBox.SelectedIndex);
        _app.SaveConfig();
    }

    private void HighlightIconColorButtons(bool isLight, MaterialPalette? m3)
    {
        string mode = (_folder.IconColorMode ?? "auto").ToLowerInvariant();
        StyleMinimalButton(IconAutoBtn, isLight, accent: mode == "auto", m3Palette: m3, radius: 8);
        StyleMinimalButton(IconBeigeBtn, isLight, accent: mode == "beige", m3Palette: m3, radius: 8);
        StyleMinimalButton(IconGrayBtn, isLight, accent: mode == "gray", m3Palette: m3, radius: 8);
        StyleMinimalButton(IconBlackBtn, isLight, accent: mode == "black", m3Palette: m3, radius: 8);
        StyleMinimalButton(IconSageBtn, isLight, accent: mode == "sage", m3Palette: m3, radius: 8);
    }

    private void IconAuto_Click(object sender, RoutedEventArgs e) => ApplyIconColorMode("auto");
    private void IconBeige_Click(object sender, RoutedEventArgs e) => ApplyIconColorMode("beige");
    private void IconGray_Click(object sender, RoutedEventArgs e) => ApplyIconColorMode("gray");
    private void IconBlack_Click(object sender, RoutedEventArgs e) => ApplyIconColorMode("black");
    private void IconSage_Click(object sender, RoutedEventArgs e) => ApplyIconColorMode("sage");

    private void ApplyIconColorMode(string mode)
    {
        _folder.IconColorMode = mode;
        _folderWindow.ApplyVisualsAndLayout();
        ApplyFolderThemeToSettings();
        RefreshItemsList(ItemsListBox.SelectedIndex);
        _app.SaveConfig();
    }

    private void ApplyAll_Click(object sender, RoutedEventArgs e)
    {
        _app.ApplyStyleToAllFolders(_folder);
    }

    private void NameBox_TextChanged(object sender, TextChangedEventArgs e) => SyncToFolderAndSave();
    private void VisualControlChanged(object sender, RoutedEventArgs e) => SyncToFolderAndSave();

    private void SnapGridCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _app.SetSnapToWindowsGrid(SnapGridCheck.IsChecked == true);
    }

    private void FpsSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing) return;
        int fps = (int)Math.Round(FpsSlider.Value);
        FpsValText.Text = $"{fps} FPS";
        _app.SetLiquidGlassFps(fps);
    }

    private void PauseFullscreenCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _app.SetPauseLiquidGlassInFullscreen(PauseFullscreenCheck.IsChecked == true);
    }

    private void PickColor_Click(object sender, RoutedEventArgs e)
    {
        var current = _folder.ParseBackgroundColor();
        using var dlg = new System.Windows.Forms.ColorDialog
        {
            FullOpen = true,
            Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B)
        };

        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            ApplyColorHex($"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}");
        }
    }

    private void SetGrid(int cols, int rows)
    {
        _folder.Columns = Math.Clamp(cols, 1, 8);
        _folder.Rows = Math.Clamp(rows, 1, 8);
        SyncToFolderAndSave();
    }

    private void Preset2x2_Click(object sender, RoutedEventArgs e)
    {
        _folder.Padding = 16;
        _folder.CellSpacing = 12;
        _folder.CornerRadius = 28;
        RadiusSlider.Value = 28;
        SetGrid(2, 2);
    }

    private void Preset3x3_Click(object sender, RoutedEventArgs e)
    {
        _folder.Padding = 16;
        _folder.CellSpacing = 12;
        _folder.CornerRadius = 28;
        RadiusSlider.Value = 28;
        SetGrid(3, 3);
    }

    private void Preset5x1_Click(object sender, RoutedEventArgs e)
    {
        _isInitializing = true;
        _folder.Columns = 5;
        _folder.Rows = 1;
        _folder.CellSize = 68;
        _folder.CellSpacing = 8;
        _folder.Padding = 10;
        _folder.CornerRadius = 44;
        _folder.TileOpacity = 0.08;
        _folder.MonochromeIcons = true;
        _folder.ShowFolderTitle = false;
        LoadFromFolder();
        _isInitializing = false;
        SyncToFolderAndSave();
    }
    private void ColMinus_Click(object sender, RoutedEventArgs e) => SetGrid(_folder.Columns - 1, _folder.Rows);
    private void ColPlus_Click(object sender, RoutedEventArgs e) => SetGrid(_folder.Columns + 1, _folder.Rows);
    private void RowMinus_Click(object sender, RoutedEventArgs e) => SetGrid(_folder.Columns, _folder.Rows - 1);
    private void RowPlus_Click(object sender, RoutedEventArgs e) => SetGrid(_folder.Columns, _folder.Rows + 1);

    private void NewFolder_Click(object sender, RoutedEventArgs e)
    {
        _app.CreateNewFolderNear(_folderWindow);
    }

    private void AddFile_Click(object sender, RoutedEventArgs e)
    {
        _folderWindow.PromptAddItem();
        RefreshItemsList(_folder.Items.Count - 1);
    }

    private void AddDirectory_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = LocalizationService.T("Выберите папку Windows для добавления", "Choose a Windows folder to add"),
            UseDescriptionForTitle = true
        };

        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
        {
            _folderWindow.AddPaths([dlg.SelectedPath]);
            RefreshItemsList(_folder.Items.Count - 1);
        }
    }

    private void EditItem_Click(object sender, RoutedEventArgs e) => EditSelectedItem();

    private void ItemsListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e) => EditSelectedItem();

    private void EditSelectedItem()
    {
        int idx = ItemsListBox.SelectedIndex;
        if (idx < 0 || idx >= _folder.Items.Count) return;

        var dlg = new EditItemWindow(_folder.Items[idx]);
        dlg.ShowDialog();
        if (dlg.Saved)
        {
            _app.SaveConfig();
            _folderWindow.ApplyVisualsAndLayout();
            RefreshItemsList(idx);
        }
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e)
    {
        int idx = ItemsListBox.SelectedIndex;
        if (idx <= 0) return;

        var item = _folder.Items[idx];
        _folder.Items.RemoveAt(idx);
        _folder.Items.Insert(idx - 1, item);
        _app.SaveConfig();
        _folderWindow.ApplyVisualsAndLayout();
        RefreshItemsList(idx - 1);
    }

    private void MoveDown_Click(object sender, RoutedEventArgs e)
    {
        int idx = ItemsListBox.SelectedIndex;
        if (idx < 0 || idx >= _folder.Items.Count - 1) return;

        var item = _folder.Items[idx];
        _folder.Items.RemoveAt(idx);
        _folder.Items.Insert(idx + 1, item);
        _app.SaveConfig();
        _folderWindow.ApplyVisualsAndLayout();
        RefreshItemsList(idx + 1);
    }

    private void RemoveItem_Click(object sender, RoutedEventArgs e)
    {
        int idx = ItemsListBox.SelectedIndex;
        if (idx < 0 || idx >= _folder.Items.Count) return;

        var item = _folder.Items[idx];
        _app.RemoveItemWithUndo(_folderWindow, item, () => RefreshItemsList(Math.Min(idx, _folder.Items.Count - 1)));
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
    }

    private void Done_Click(object sender, RoutedEventArgs e) => Close();

    private sealed class ItemRowViewModel
    {
        public ShortcutItem Model { get; }
        private readonly FolderModel _folder;
        public string Name => Model.Name;
        public ImageSource? Icon
        {
            get
            {
                var (hi, sh, _) = _folder.GetIconPalette();
                bool harmonize = string.IsNullOrWhiteSpace(_folder.IconColorMode) ||
                                 _folder.IconColorMode.Equals("auto", StringComparison.OrdinalIgnoreCase);
                return IconExtractor.GetIcon(Model.TargetPath, Model.CustomIconPath, 48, _folder.MonochromeIcons, hi, sh, harmonize);
            }
        }

        public ItemRowViewModel(ShortcutItem model, FolderModel folder)
        {
            Model = model;
            _folder = folder;
        }
    }
}
