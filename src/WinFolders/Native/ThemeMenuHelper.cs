using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinFolders.Models;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;

namespace WinFolders.Native;

/// <summary>
/// Styles WPF ContextMenu, MenuItem, and Separator to be minimalist, rounded,
/// fast (no software DropShadowEffect on 4K), and themed to match the folder.
/// </summary>
public static class ThemeMenuHelper
{
    public static void ApplyFolderTheme(ContextMenu menu, FolderModel folder)
    {
        bool isLight = folder.IsLightTheme();
        bool isM3 = folder.MaterialYouStyle;
        var baseColor = folder.ParseBackgroundColor();
        var m3 = folder.GetMaterialPalette();

        var bgBrush = isM3
            ? new SolidColorBrush(Color.FromArgb(248, m3.SurfaceContainer.R, m3.SurfaceContainer.G, m3.SurfaceContainer.B))
            : new SolidColorBrush(Color.FromArgb(242, baseColor.R, baseColor.G, baseColor.B));
        bgBrush.Freeze();

        var borderBrush = isM3
            ? new SolidColorBrush(m3.OutlineVariant)
            : new SolidColorBrush(isLight
                ? Color.FromArgb(62, 15, 23, 42)
                : Color.FromArgb(52, 255, 255, 255));
        borderBrush.Freeze();

        var outerHaloBrush = new SolidColorBrush(Color.FromArgb((byte)(isM3 ? 34 : 45), 0, 0, 0));
        outerHaloBrush.Freeze();

        var textBrush = isM3
            ? new SolidColorBrush(m3.OnSurface)
            : new SolidColorBrush(isLight ? Color.FromRgb(15, 23, 42) : Color.FromRgb(241, 245, 249));
        textBrush.Freeze();

        var hoverBrush = isM3
            ? new SolidColorBrush(m3.TileHover)
            : new SolidColorBrush(isLight ? Color.FromArgb(24, 15, 23, 42) : Color.FromArgb(32, 255, 255, 255));
        hoverBrush.Freeze();

        var sepBrush = new SolidColorBrush(isLight
            ? Color.FromArgb(28, 15, 23, 42)
            : Color.FromArgb(28, 255, 255, 255));
        sepBrush.Freeze();

        var accentBrush = isM3
            ? new SolidColorBrush(m3.Accent)
            : new SolidColorBrush(Color.FromRgb(59, 130, 246));
        accentBrush.Freeze();

        menu.OverridesDefaultStyle = true;
        menu.HasDropShadow = false;
        menu.Background = System.Windows.Media.Brushes.Transparent;
        menu.BorderThickness = new Thickness(0);
        menu.Padding = new Thickness(0);
        menu.Template = BuildContextMenuTemplate(bgBrush, borderBrush, outerHaloBrush, isM3 ? 18 : 14);

        var itemStyle = BuildMenuItemStyle(textBrush, hoverBrush, accentBrush, isM3 ? 11 : 8);
        var sepStyle = BuildSeparatorStyle(sepBrush);

        foreach (object? obj in menu.Items)
        {
            if (obj is MenuItem mi)
            {
                mi.Style = itemStyle;
            }
            else if (obj is Separator sep)
            {
                sep.Style = sepStyle;
            }
        }
    }

    private static ControlTemplate BuildContextMenuTemplate(
        SolidColorBrush bgBrush,
        SolidColorBrush borderBrush,
        SolidColorBrush outerHaloBrush,
        double radius)
    {
        var template = new ControlTemplate(typeof(ContextMenu));

        // Lightweight vector halo instead of software DropShadowEffect (instant response on 4K displays)
        var halo = new FrameworkElementFactory(typeof(Border));
        halo.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius + 1));
        halo.SetValue(Border.BorderBrushProperty, outerHaloBrush);
        halo.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        halo.SetValue(Border.BackgroundProperty, System.Windows.Media.Brushes.Transparent);

        var card = new FrameworkElementFactory(typeof(Border));
        card.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        card.SetValue(Border.BackgroundProperty, bgBrush);
        card.SetValue(Border.BorderBrushProperty, borderBrush);
        card.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        card.SetValue(Border.PaddingProperty, new Thickness(5));
        card.SetValue(FrameworkElement.MinWidthProperty, 196.0);

        var itemsPresenter = new FrameworkElementFactory(typeof(ItemsPresenter));
        card.AppendChild(itemsPresenter);
        halo.AppendChild(card);

        template.VisualTree = halo;
        return template;
    }

    private static Style BuildMenuItemStyle(SolidColorBrush textBrush, SolidColorBrush hoverBrush, SolidColorBrush accentBrush, double itemRadius)
    {
        var style = new Style(typeof(MenuItem));
        style.Setters.Add(new Setter(FrameworkElement.OverridesDefaultStyleProperty, true));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.ForegroundProperty, textBrush));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.FontFamilyProperty, new System.Windows.Media.FontFamily("Segoe UI")));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.FontSizeProperty, 12.5));
        style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));

        var template = new ControlTemplate(typeof(MenuItem));

        var border = new FrameworkElementFactory(typeof(Border));
        border.Name = "ItemBd";
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(itemRadius));
        border.SetValue(Border.BackgroundProperty, System.Windows.Media.Brushes.Transparent);
        border.SetValue(Border.PaddingProperty, new Thickness(10, 7, 12, 7));
        border.SetValue(Border.MarginProperty, new Thickness(0, 1, 0, 1));

        var grid = new FrameworkElementFactory(typeof(Grid));
        var colText = new FrameworkElementFactory(typeof(ColumnDefinition));
        colText.SetValue(ColumnDefinition.WidthProperty, new GridLength(1, GridUnitType.Star));
        var colCheck = new FrameworkElementFactory(typeof(ColumnDefinition));
        colCheck.SetValue(ColumnDefinition.WidthProperty, GridLength.Auto);
        grid.AppendChild(colText);
        grid.AppendChild(colCheck);

        var header = new FrameworkElementFactory(typeof(ContentPresenter));
        header.SetValue(ContentPresenter.ContentSourceProperty, "Header");
        header.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        header.SetValue(UIElement.IsHitTestVisibleProperty, false);
        header.SetValue(Grid.ColumnProperty, 0);

        var checkMark = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
        checkMark.Name = "CheckGlyph";
        checkMark.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M 1,5 L 4,8 L 10,1.5"));
        checkMark.SetValue(FrameworkElement.WidthProperty, 11.0);
        checkMark.SetValue(FrameworkElement.HeightProperty, 10.0);
        checkMark.SetValue(System.Windows.Shapes.Shape.StrokeProperty, accentBrush);
        checkMark.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, 1.6);
        checkMark.SetValue(System.Windows.Shapes.Shape.StrokeStartLineCapProperty, PenLineCap.Round);
        checkMark.SetValue(System.Windows.Shapes.Shape.StrokeEndLineCapProperty, PenLineCap.Round);
        checkMark.SetValue(System.Windows.Shapes.Shape.StrokeLineJoinProperty, PenLineJoin.Round);
        checkMark.SetValue(FrameworkElement.MarginProperty, new Thickness(12, 0, 0, 0));
        checkMark.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        checkMark.SetValue(UIElement.IsHitTestVisibleProperty, false);
        checkMark.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
        checkMark.SetValue(Grid.ColumnProperty, 1);

        grid.AppendChild(header);
        grid.AppendChild(checkMark);
        border.AppendChild(grid);
        template.VisualTree = border;

        var highlightTrigger = new Trigger { Property = MenuItem.IsHighlightedProperty, Value = true };
        highlightTrigger.Setters.Add(new Setter(Border.BackgroundProperty, hoverBrush, "ItemBd"));
        template.Triggers.Add(highlightTrigger);

        var checkedTrigger = new Trigger { Property = MenuItem.IsCheckedProperty, Value = true };
        checkedTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "CheckGlyph"));
        template.Triggers.Add(checkedTrigger);

        style.Setters.Add(new Setter(System.Windows.Controls.Control.TemplateProperty, template));
        return style;
    }

    private static Style BuildSeparatorStyle(SolidColorBrush sepBrush)
    {
        var style = new Style(typeof(Separator));
        style.Setters.Add(new Setter(FrameworkElement.OverridesDefaultStyleProperty, true));
        var template = new ControlTemplate(typeof(Separator));

        var line = new FrameworkElementFactory(typeof(Border));
        line.SetValue(FrameworkElement.HeightProperty, 1.0);
        line.SetValue(Border.BackgroundProperty, sepBrush);
        line.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 4, 8, 4));
        template.VisualTree = line;

        style.Setters.Add(new Setter(System.Windows.Controls.Control.TemplateProperty, template));
        return style;
    }
}
