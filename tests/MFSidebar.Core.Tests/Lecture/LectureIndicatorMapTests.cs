using Xunit;
using MFSidebar.Core.Lecture;

namespace MFSidebar.Core.Tests;

public class LectureIndicatorMapTests
{
    [Fact]
    public void WindowBounds_scales_physical_to_dip()
    {
        var b = LectureIndicatorMap.WindowBounds((1920, 0, 1920, 1080), 0.5);
        Assert.Equal(960, b.Left);
        Assert.Equal(0, b.Top);
        Assert.Equal(960, b.Width);
        Assert.Equal(540, b.Height);
    }

    [Fact]
    public void WindowBounds_keeps_negative_origin()
    {
        var b = LectureIndicatorMap.WindowBounds((-1920, -100, 1920, 1080), 1.0);
        Assert.Equal(-1920, b.Left);
        Assert.Equal(-100, b.Top);
        Assert.Equal(1920, b.Width);
    }

    [Fact]
    public void IsInside_is_half_open_interval()
    {
        var b = (0, 0, 100, 50);
        Assert.True(LectureIndicatorMap.IsInside(0, 0, b));
        Assert.True(LectureIndicatorMap.IsInside(99, 49, b));
        Assert.False(LectureIndicatorMap.IsInside(100, 0, b));
        Assert.False(LectureIndicatorMap.IsInside(0, 50, b));
        Assert.False(LectureIndicatorMap.IsInside(-1, 0, b));
    }

    [Fact]
    public void IsInside_supports_negative_origin()
    {
        var b = (-1920, 0, 1920, 1080);
        Assert.True(LectureIndicatorMap.IsInside(-1920, 0, b));
        Assert.True(LectureIndicatorMap.IsInside(-1, 1079, b));
        Assert.False(LectureIndicatorMap.IsInside(0, 0, b));
        Assert.False(LectureIndicatorMap.IsInside(-1921, 0, b));
    }

    [Fact]
    public void Fraction_center_of_source()
    {
        var (fx, fy) = LectureIndicatorMap.Fraction(500, 250, (0, 0, 1000, 500));
        Assert.Equal(0.5, fx, 3);
        Assert.Equal(0.5, fy, 3);
    }

    [Fact]
    public void Fraction_clamps_outside_to_0_1()
    {
        var (fx, fy) = LectureIndicatorMap.Fraction(5000, -800, (0, 0, 100, 100));
        Assert.Equal(1.0, fx, 3);
        Assert.Equal(0.0, fy, 3);
    }

    [Fact]
    public void Fraction_with_negative_origin()
    {
        var (fx, fy) = LectureIndicatorMap.Fraction(-960, 540, (-1920, 0, 1920, 1080));
        Assert.Equal(0.5, fx, 3);
        Assert.Equal(0.5, fy, 3);
    }

    [Fact]
    public void FromFraction_maps_projection_to_canvas_dip()
    {
        var (x, y) = LectureIndicatorMap.FromFraction(0.25, 0.75, (1920, 0, 1920, 1080), 0.5);
        Assert.Equal(240, x, 3);   // 0.25 * 1920 * 0.5
        Assert.Equal(405, y, 3);   // 0.75 * 1080 * 0.5
    }

    [Fact]
    public void FromFraction_zero_size_is_origin()
    {
        var (x, y) = LectureIndicatorMap.FromFraction(0.9, 0.9, (10, 10, 0, 0), 1.0);
        Assert.Equal(0, x);
        Assert.Equal(0, y);
    }

    [Fact]
    public void Fraction_of_zero_width_does_not_divide_by_zero()
    {
        var (fx, fy) = LectureIndicatorMap.Fraction(5, 5, (0, 0, 0, 0));
        Assert.Equal(0.0, fx, 3);
        Assert.Equal(0.0, fy, 3);
    }
}
