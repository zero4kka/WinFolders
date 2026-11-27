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
    private bool _isInitializing = true;

    private readonly ObservableCollection<ItemRowViewModel> _itemRows = [];

    private static readonly (string Name, string Hex)[] ColorPresets =
    [
        ("Тёмная", "#121216"),
        ("Светлая", "#F5F7FA"),
        ("Синяя", "#1A365D"),
        ("Фиолетовая", "#3B1C4A"),
        ("Изумрудная", "#144234"),
        ("Бордовая", "#4C1D24"),
        ("Графит", "#262830")
    ];

    public FolderSettingsWindow(FolderWindow folderWindow, App app)
    {
        InitializeComponent();
        _folderWindow = folderWindow;
        _folder = folderWindow.Folder;
        _app = app;

        SourceInitialized += (_, _) => DesktopWindowHelper.HideFromAltTab(this);
        Loaded += OnLoaded;

        BuildSwatches();
        LoadFromFolder();
        ItemsListBox.ItemsSource = _itemRows;
        RefreshItemsList();
        ApplyLocalization();
        ApplyFolderThemeToSettings();
        _isInitializing = false;
    }

    public void ApplyLocalization()
    {
        Title = LocalizationService.T("Настройки папки", "Folder Settings");
        NewFolderBtn.Content = LocalizationService.T("+ Папка", "+ Folder");
        GridLabel.Text = LocalizationService.T("Сетка", "Grid");
        ColorLabel.Text = LocalizationService.T("Цвет", "Color");
        TransparencyLabel.Text = LocalizationService.T("Прозрачность", "Transparency");
        SizeLabel.Text = LocalizationService.T("Размер", "Size");
        RadiusLabel.Text = LocalizationService.T("Углы", "Corners");
        SnapLabel.Text = LocalizationService.T("Выравнивание по сетке Windows", "Snap to Windows grid");
        PauseFullscreenLabel.Text = LocalizationService.T("Пауза Liquid Glass на весь экран", "Pause Liquid Glass in fullscreen");
        GlassLabel.Text = LocalizationService.T("Блик и рамка стекла", "Glass rim & border");
        TilesLabel.Text = LocalizationService.T("Подложки под иконками", "Icon tile backgrounds");
        ShowTitleLabel.Text = LocalizationService.T("Название на виджете", "Show folder title");
        ItemsLabel.Text = LocalizationService.T("Приложения", "Apps");
        AddFileBtn.Content = LocalizationService.T("+ Файл", "+ App");
        AddDirBtn.Content = LocalizationService.T("+ Папка", "+ Folder");
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        PositionNextToFolder();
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
        var baseColor = _folder.ParseBackgroundColor();

        // Truly translucent settings card in the exact color of the folder (legible yet sleek over live wallpaper)
        double panelOpacity = Math.Clamp(0.84 + (_folder.BackgroundOpacity - 0.30) * 0.14, 0.78, 0.94);
        byte alpha = (byte)Math.Round(panelOpacity * 255);

        double r = Math.Clamp(_folder.CornerRadius, 12, 28);
        RootBorder.CornerRadius = new CornerRadius(r);
        RootBorder.Background = new SolidColorBrush(Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B));
        RootBorder.BorderBrush = new SolidColorBrush(isLight
            ? Color.FromArgb(145, 255, 255, 255)
            : Color.FromArgb(50, 255, 255, 255));

        var primaryText = new SolidColorBrush(isLight ? Color.FromRgb(15, 23, 42) : Color.FromRgb(243, 244, 246));
        var secondaryText = new SolidColorBrush(isLight ? Color.FromArgb(190, 30, 41, 59) : Color.FromArgb(200, 226, 232, 240));
        var dividerBrush = new SolidColorBrush(isLight ? Color.FromArgb(32, 15, 23, 42) : Color.FromArgb(30, 255, 255, 255));

        NameBox.Foreground = primaryText;
        NameBox.CaretBrush = primaryText;
        NameBox.BorderBrush = dividerBrush;

        TextBlock[] labels =
        [
            GridLabel, ColorLabel, TransparencyLabel, SizeLabel, RadiusLabel,
            SnapLabel, LiquidGlassLabel, FpsLabel, FpsValText, PauseFullscreenLabel, GlassLabel, TilesLabel, ShowTitleLabel, ItemsLabel,
            ColsValText, RowsValText, CrossText, TransparencyValText, CellSizeValText, RadiusValText
        ];
        foreach (var tb in labels) tb.Foreground = secondaryText;
        ColsValText.Foreground = primaryText;
        RowsValText.Foreground = primaryText;

        Divider1.Background = dividerBrush;
        Divider2.Background = dividerBrush;

        ListContainer.Background = new SolidColorBrush(isLight ? Color.FromArgb(20, 0, 0, 0) : Color.FromArgb(36, 0, 0, 0));
        ListContainer.BorderBrush = dividerBrush;
        ItemsListBox.Foreground = primaryText;

        System.Windows.Controls.Button[] buttons =
        [
            NewFolderBtn, CloseBtn, Preset2Btn, Preset3Btn, Preset4Btn,
            ColMinusBtn, ColPlusBtn, RowMinusBtn, RowPlusBtn,
            AddFileBtn, AddDirBtn, EditItemBtn, UpBtn, DownBtn, RemoveBtn
        ];
        foreach (var b in buttons) StyleMinimalButton(b, isLight, accent: b == NewFolderBtn);
    }

    private static void StyleMinimalButton(System.Windows.Controls.Button btn, bool isLight, bool accent = false)
    {
        var normalBg = accent
            ? new SolidColorBrush(Color.FromArgb(225, 37, 99, 235))
            : new SolidColorBrush(isLight ? Color.FromArgb(26, 15, 23, 42) : Color.FromArgb(28, 255, 255, 255));
        var hoverBg = accent
            ? new SolidColorBrush(Color.FromArgb(250, 59, 130, 246))
            : new SolidColorBrush(isLight ? Color.FromArgb(46, 15, 23, 42) : Color.FromArgb(52, 255, 255, 255));
        var fg = accent
            ? System.Windows.Media.Brushes.White
            : new SolidColorBrush(isLight ? Color.FromRgb(15, 23, 42) : Color.FromRgb(243, 244, 246));

        btn.Background = normalBg;
        btn.Foreground = fg;
        btn.BorderThickness = new Thickness(0);
        btn.Cursor = Cursors.Hand;

        var template = new ControlTemplate(typeof(System.Windows.Controls.Button));
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.Name = "Bd";
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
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
        foreach (var (name, hex) in ColorPresets)
        {
            var color = (Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
            var btn = new System.Windows.Controls.Button
            {
                Width = 22,
                Height = 22,
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = name,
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
            ToolTip = "Свой цвет...",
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
        FpsSlider.Value = Math.Clamp(_app.Config.LiquidGlassFps, 5, 60);
        PauseFullscreenCheck.IsChecked = _app.Config.PauseLiquidGlassInFullscreen;
        LiquidGlassOptionsPanel.Visibility = _folder.LiquidGlassEnabled ? Visibility.Visible : Visibility.Collapsed;
        BlurCheck.IsChecked = _folder.ShowRimAndBorder;
        TileBgCheck.IsChecked = _folder.ShowTileBackground;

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
        FpsValText.Text = $"{(int)FpsSlider.Value} FPS";
    }

    private void SyncToFolderAndSave()
    {
        if (_isInitializing) return;

        _folder.Name = string.IsNullOrWhiteSpace(NameBox.Text) ? "Папка" : NameBox.Text.Trim();
        _folder.ShowFolderTitle = ShowTitleCheck.IsChecked == true;
        _folder.CellSize = CellSizeSlider.Value;
        _folder.CornerRadius = RadiusSlider.Value;
        // Convert Transparency (0..100%) -> BackgroundOpacity (1.0..0.0)
        _folder.BackgroundOpacity = Math.Clamp(1.0 - (TransparencySlider.Value / 100.0), 0.0, 1.0);
        _folder.LiquidGlassEnabled = LiquidGlassCheck.IsChecked == true;
        LiquidGlassOptionsPanel.Visibility = _folder.LiquidGlassEnabled ? Visibility.Visible : Visibility.Collapsed;
        _folder.ShowRimAndBorder = BlurCheck.IsChecked == true;
        _folder.ShowTileBackground = TileBgCheck.IsChecked == true;

        UpdateLabels();
        _folderWindow.ApplyVisualsAndLayout();
        ApplyFolderThemeToSettings();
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
            _itemRows.Add(new ItemRowViewModel(item));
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
            try { DragMove(); } catch { }
        }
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
        _folder.Columns = Math.Clamp(cols, 2, 6);
        _folder.Rows = Math.Clamp(rows, 2, 6);
        SyncToFolderAndSave();
    }

    private void Preset2x2_Click(object sender, RoutedEventArgs e) => SetGrid(2, 2);
    private void Preset3x3_Click(object sender, RoutedEventArgs e) => SetGrid(3, 3);
    private void Preset4x2_Click(object sender, RoutedEventArgs e) => SetGrid(4, 2);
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
            Description = "Выберите папку Windows для добавления",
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

        _folder.Items.RemoveAt(idx);
        _app.SaveConfig();
        _folderWindow.ApplyVisualsAndLayout();
        RefreshItemsList(Math.Min(idx, _folder.Items.Count - 1));
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
    }

    private void Done_Click(object sender, RoutedEventArgs e) => Close();

    private sealed class ItemRowViewModel
    {
        public ShortcutItem Model { get; }
        public string Name => Model.Name;
        public ImageSource? Icon => IconExtractor.GetIcon(Model.TargetPath, Model.CustomIconPath, 48);

        public ItemRowViewModel(ShortcutItem model) => Model = model;
    }
}
