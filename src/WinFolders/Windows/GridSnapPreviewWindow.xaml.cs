using System.Windows;
using WinFolders.Native;

namespace WinFolders.Windows;

/// <summary>
/// Click-through ghost outline showing the exact Windows desktop grid snap target while dragging a folder.
/// </summary>
public partial class GridSnapPreviewWindow : Window
{
    public GridSnapPreviewWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => DesktopWindowHelper.MakeClickThroughOverlay(this);
    }

    public void UpdateTarget(double left, double top, double width, double height, double cornerRadius)
    {
        Left = left;
        Top = top;
        Width = width;
        Height = height;
        GhostBorder.CornerRadius = new CornerRadius(Math.Clamp(cornerRadius, 0, Math.Min(width, height) / 2.0));
        if (!IsVisible) Show();
    }
}
