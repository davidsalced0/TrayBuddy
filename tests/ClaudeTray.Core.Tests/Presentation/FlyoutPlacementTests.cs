using ClaudeTray.Core.Presentation;

namespace ClaudeTray.Core.Tests.Presentation;

public class FlyoutPlacementTests
{
    // A 1920x1080 monitor at the origin with a 48 px taskbar.
    private static readonly PixelRect Monitor = new(0, 0, 1920, 1080);
    private static readonly PixelPoint Anchor = new(1850, 1060);

    [Theory]
    [InlineData(0, 0, 1920, 1032, TaskbarEdge.Bottom)]
    [InlineData(0, 48, 1920, 1080, TaskbarEdge.Top)]
    [InlineData(48, 0, 1920, 1080, TaskbarEdge.Left)]
    [InlineData(0, 0, 1872, 1080, TaskbarEdge.Right)]
    public void Detects_the_taskbar_edge_from_the_work_area(int l, int t, int r, int b, TaskbarEdge expected) =>
        Assert.Equal(expected, FlyoutPlacement.DetectEdge(new PixelRect(l, t, r, b), Monitor, Anchor));

    [Theory]
    [InlineData(1850, 1075, TaskbarEdge.Bottom)]
    [InlineData(1915, 600, TaskbarEdge.Right)]
    [InlineData(5, 600, TaskbarEdge.Left)]
    [InlineData(900, 3, TaskbarEdge.Top)]
    public void Auto_hidden_taskbar_uses_the_edge_nearest_to_the_click(int x, int y, TaskbarEdge expected) =>
        Assert.Equal(expected, FlyoutPlacement.DetectEdge(Monitor, Monitor, new PixelPoint(x, y)));

    [Fact]
    public void Bottom_taskbar_centers_the_window_over_the_icon_just_above_the_taskbar()
    {
        var work = new PixelRect(0, 0, 1920, 1032);

        var r = FlyoutPlacement.Calculate(work, Monitor, new PixelPoint(1700, 1060), 380, 500, 12, 6);

        Assert.Equal(new PixelRect(1510, 526, 1890, 1026), r);
    }

    [Fact]
    public void The_window_stays_inside_the_margin_when_the_icon_is_near_the_screen_edge()
    {
        var work = new PixelRect(0, 0, 1920, 1032);

        var r = FlyoutPlacement.Calculate(work, Monitor, Anchor, 380, 500, 12, 6);

        Assert.Equal(new PixelRect(1528, 526, 1908, 1026), r);
    }

    [Fact]
    public void Top_taskbar_hangs_the_window_below_it_centered_on_the_icon()
    {
        var r = FlyoutPlacement.Calculate(new PixelRect(0, 48, 1920, 1080), Monitor, new PixelPoint(1700, 10), 380, 500, 12, 6);

        Assert.Equal(new PixelRect(1510, 54, 1890, 554), r);
    }

    [Fact]
    public void Left_taskbar_puts_the_window_beside_it_centered_on_the_icon()
    {
        var r = FlyoutPlacement.Calculate(new PixelRect(48, 0, 1920, 1080), Monitor, new PixelPoint(20, 600), 380, 500, 12, 6);

        Assert.Equal(new PixelRect(54, 350, 434, 850), r);
    }

    [Fact]
    public void Right_taskbar_puts_the_window_beside_it_clamped_to_the_bottom()
    {
        var r = FlyoutPlacement.Calculate(new PixelRect(0, 0, 1872, 1080), Monitor, new PixelPoint(1900, 1050), 380, 500, 12, 6);

        Assert.Equal(new PixelRect(1486, 568, 1866, 1068), r);
    }

    [Fact]
    public void Second_monitor_to_the_left_uses_its_own_coordinates()
    {
        var bounds = new PixelRect(-1920, 0, 0, 1080);
        var work = new PixelRect(-1920, 0, 0, 1032);

        var r = FlyoutPlacement.Calculate(work, bounds, new PixelPoint(-300, 1060), 380, 500, 12, 6);

        Assert.Equal(new PixelRect(-490, 526, -110, 1026), r);
    }

    [Fact]
    public void Oversized_windows_shrink_to_fit_inside_the_margins()
    {
        var work = new PixelRect(0, 0, 400, 300);
        var bounds = new PixelRect(0, 0, 400, 340);

        var r = FlyoutPlacement.Calculate(work, bounds, new PixelPoint(390, 320), 900, 900, 12, 6);

        Assert.Equal(new PixelRect(12, 12, 388, 294), r);
    }
}
