namespace Tnzi.Imaging.Tests;

/// <summary>
/// 画刷取色与源覆盖混合的数学。
/// </summary>
public class BrushAndBlendTests
{
    [Fact]
    public void LinearGradient_HitsBothEndpointsAndTheMidpoint_AndClampsBeyond()
    {
        var brush = new LinearGradientBrush(new PointF(0.5f, 0), new PointF(10.5f, 0), new Rgba32(0, 0, 0, 255), new Rgba32(255, 255, 255, 55));
        var image = new RasterImage(14, 2);

        new RasterCanvas(image).FillPath(brush, new PathBuilder().AddRectangle(new RectangleF(0, 0, 14, 2)).Build());

        // 像素 x 的中心在 x + 0.5：像素 0 在起点上，像素 10 在终点上，像素 5 恰好在中点（t = 0.5）。
        image[0, 0].ShouldBe(new Rgba32(0, 0, 0, 255));
        image[10, 0].ShouldBe(new Rgba32(255, 255, 255, 55));
        image[5, 1].ShouldBe(new Rgba32(128, 128, 128, 155));
        image[13, 0].ShouldBe(new Rgba32(255, 255, 255, 55));
        image[2, 0].R.ShouldBe((byte)51);
    }

    [Fact]
    public void LinearGradient_ProjectsOntoTheAxis()
    {
        var brush = new LinearGradientBrush(new PointF(0, 0), new PointF(10, 10), Rgba32.Black, Rgba32.White);
        var image = new RasterImage(10, 10);

        new RasterCanvas(image).FillPath(brush, new PathBuilder().AddRectangle(new RectangleF(0, 0, 10, 10)).Build());

        // 同一条垂直于轴线的直线上颜色相同。
        image[2, 7].ShouldBe(image[7, 2]);
        image[0, 9].ShouldBe(image[5, 4]);
        image[1, 1].R.ShouldBeLessThan(image[2, 2].R);
    }

    [Fact]
    public void LinearGradient_WithCoincidentPoints_PaintsTheEndColor()
    {
        var brush = new LinearGradientBrush(new PointF(3, 3), new PointF(3, 3), Rgba32.Black, new Rgba32(1, 2, 3));
        var image = new RasterImage(5, 5);

        new RasterCanvas(image).FillPath(brush, new PathBuilder().AddRectangle(new RectangleF(0, 0, 5, 5)).Build());

        image.GetPixelSpan().ToArray().ShouldAllBe(p => p == new Rgba32(1, 2, 3));
    }

    [Fact]
    public void LinearGradient_RejectsNonFinitePoints()
    {
        Should.Throw<ArgumentException>(() => new LinearGradientBrush(new PointF(float.NaN, 0), new PointF(1, 1), Rgba32.Black, Rgba32.White));
        Should.Throw<ArgumentException>(() => new LinearGradientBrush(new PointF(0, 0), new PointF(1, float.PositiveInfinity), Rgba32.Black, Rgba32.White));
    }

    [Fact]
    public void SolidBrush_ExposesItsColor()
    {
        new SolidBrush(new Rgba32(1, 2, 3, 4)).Color.ShouldBe(new Rgba32(1, 2, 3, 4));
    }

    [Fact]
    public void Blend_OpaqueSourceAtFullStrength_IsTheSource()
    {
        var source = new Rgba32(12, 34, 56);
        foreach (var destination in new[] { Rgba32.White, Rgba32.Transparent, new Rgba32(200, 100, 0, 77) })
        {
            PixelBlender.SourceOver(destination, source, 1f).ShouldBe(source);
        }
    }

    [Fact]
    public void Blend_AColorOverItself_KeepsTheColor()
    {
        for (var value = 0; value < 256; value += 15)
        {
            var color = new Rgba32((byte)value, (byte)(255 - value), (byte)(value / 2));
            foreach (var factor in new[] { 0.01f, 0.3f, 0.5f, 0.77f, 0.999f })
            {
                PixelBlender.SourceOver(color, color, factor).ShouldBe(color);
            }

            // 半透明的颜色盖在自己上：颜色不变，alpha 按 sa + da·(1 - sa) 增加。
            var translucent = color with { A = 100 };
            var blended = PixelBlender.SourceOver(translucent, translucent, 1f);
            (blended with { A = 100 }).ShouldBe(translucent);
            blended.A.ShouldBe((byte)Math.Round((100 + (100 * (1 - (100 / 255d)))), MidpointRounding.AwayFromZero));
        }
    }

    [Fact]
    public void Blend_FollowsTheSourceOverFormula()
    {
        var destination = new Rgba32(40, 200, 90, 180);
        var source = new Rgba32(250, 20, 130, 160);
        const float factor = 0.6f;

        var sa = 160 / 255d * factor;
        var dw = 180 / 255d * (1 - sa);
        var alpha = sa + dw;

        var result = PixelBlender.SourceOver(destination, source, factor);

        ((double)result.A).ShouldBe(alpha * 255, 0.5 + 1e-4);
        ((double)result.R).ShouldBe(((250 * sa) + (40 * dw)) / alpha, 0.5 + 1e-4);
        ((double)result.G).ShouldBe(((20 * sa) + (200 * dw)) / alpha, 0.5 + 1e-4);
        ((double)result.B).ShouldBe(((130 * sa) + (90 * dw)) / alpha, 0.5 + 1e-4);
    }

    [Fact]
    public void Blend_TransparentSource_OrZeroFactor_LeavesTheDestination()
    {
        var destination = new Rgba32(1, 2, 3, 4);

        PixelBlender.SourceOver(destination, new Rgba32(200, 200, 200, 0), 1f).ShouldBe(destination);
        PixelBlender.SourceOver(destination, Rgba32.White, 0f).ShouldBe(destination);
    }
}
