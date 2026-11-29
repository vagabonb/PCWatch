using System.Windows;
using System.Windows.Controls;
using RenderWatch.Core.Models;

namespace RenderWatch.App.Views;

public partial class NotchHeader : UserControl
{
    public const double RingWidth = 34;
    public const double IslandWidth = 92;
    public const double IslandHeight = 20;
    public const double SideIslandWidth = 38;
    public const double SideIslandHeight = 44;
    public const double MemoryBarWidth = 108;
    public const double MemoryBarHeight = 11;

    public static readonly DependencyProperty IsVerticalProperty =
        DependencyProperty.Register(nameof(IsVertical), typeof(bool), typeof(NotchHeader));

    public bool IsVertical
    {
        get => (bool)GetValue(IsVerticalProperty);
        set => SetValue(IsVerticalProperty, value);
    }

    public static readonly DependencyProperty UseTransparentSurfaceProperty =
        DependencyProperty.Register(nameof(UseTransparentSurface), typeof(bool), typeof(NotchHeader));

    public bool UseTransparentSurface
    {
        get => (bool)GetValue(UseTransparentSurfaceProperty);
        set => SetValue(UseTransparentSurfaceProperty, value);
    }

    public NotchHeader() => InitializeComponent();

    internal static double WidthFor(NotchLayout layout, bool vertical) => layout switch
    {
        NotchLayout.Island => vertical ? SideIslandWidth : IslandWidth,
        NotchLayout.MemoryBar => vertical ? MemoryBarHeight : MemoryBarWidth,
        _ => RingWidth
    };

    internal static double TopInsetFor(NotchLayout layout) => layout switch
    {
        NotchLayout.Island => 0,
        NotchLayout.MemoryBar => 2,
        _ => 6
    };
}
