namespace Tnzi.Imaging.Tests;

/// <summary>
/// 贴图：位置与越界、整体不透明度、裁剪路径只碰被覆盖的像素、贴自己。
/// </summary>
public class RasterCanvasImageTests
{
    [Fact]
    public void DrawImage_CopiesAnOpaqueSourceExactly_ClippedToTheTarget()
    {
        var source = ProcessingSamples.Pattern(6, 5);
        var target = new RasterImage(10, 8, Rgba32.White);

        new RasterCanvas(target).DrawImage(source, new Point(-2, 4));

        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 10; x++)
            {
                var inside = x < 4 && y >= 4;
                target[x, y].ShouldBe(inside ? source[x + 2, y - 4] : Rgba32.White, $"pixel ({x}, {y})");
            }
        }
    }

    [Fact]
    public void DrawImage_EntirelyOutside_OrExtremeLocation_ChangesNothing()
    {
        var source = ProcessingSamples.Pattern(6, 5);
        var target = new RasterImage(10, 8, Rgba32.White);
        var canvas = new RasterCanvas(target);

        canvas.DrawImage(source, new Point(10, 0));
        canvas.DrawImage(source, new Point(-6, 0));
        canvas.DrawImage(source, new Point(int.MaxValue, int.MaxValue));
        canvas.DrawImage(source, new Point(int.MinValue, int.MinValue));
        canvas.DrawImage(source, new Point(0, 0), opacity: 0f);

        target.GetPixelSpan().ToArray().ShouldAllBe(p => p == Rgba32.White);
    }

    [Fact]
    public void Opacity_ScalesTheSourceAlpha()
    {
        var target = new RasterImage(3, 1);
        target[0, 0] = new Rgba32(0, 0, 0);
        target[1, 0] = Rgba32.Transparent;
        target[2, 0] = new Rgba32(0, 0, 0);
        var source = new RasterImage(3, 1);
        source[0, 0] = new Rgba32(200, 100, 50);
        source[1, 0] = new Rgba32(200, 100, 50);
        source[2, 0] = new Rgba32(200, 100, 50, 128);

        new RasterCanvas(target).DrawImage(source, Point.Empty, opacity: 0.5f);

        // 不透明底：结果 = 0.5·源 + 0.5·底，四舍五入。
        target[0, 0].ShouldBe(new Rgba32(100, 50, 25));

        // 透明底：颜色就是源色，alpha = 0.5·255 = 127.5 → 128。
        target[1, 0].ShouldBe(new Rgba32(200, 100, 50, 128));

        // 半透明的源再乘不透明度：sa = 128/255·0.5。
        var sa = 128 / 255d * 0.5;
        target[2, 0].ShouldBe(new Rgba32((byte)Math.Round(200 * sa), (byte)Math.Round(100 * sa), (byte)Math.Round(50 * sa)));
    }

    [Fact]
    public void ClippedDrawImage_PixelAlignedClip_TouchesOnlyCoveredPixels()
    {
        var source = ProcessingSamples.Pattern(20, 20);
        var target = new RasterImage(20, 20, Rgba32.White);
        var clip = new PathBuilder().AddRectangle(RectangleF.FromLTRB(5, 6, 12, 10)).Build();

        new RasterCanvas(target).DrawImage(source, Point.Empty, clip);

        for (var y = 0; y < 20; y++)
        {
            for (var x = 0; x < 20; x++)
            {
                var inside = x is >= 5 and < 12 && y is >= 6 and < 10;
                target[x, y].ShouldBe(inside ? source[x, y] : Rgba32.White, $"pixel ({x}, {y})");
            }
        }
    }

    [Fact]
    public void ClippedDrawImage_CircleClip_IsWeightedByCoverage()
    {
        // 同一条路径先在透明图上填一遍得到每个像素的覆盖率，再拿它当裁剪路径贴图：
        // 覆盖率为 0 的像素一个都不能动，满覆盖的像素就是源像素，边缘按覆盖率混合。
        var clip = new PathBuilder().AddEllipse(new PointF(16.2f, 15.7f), 9.3f, 7.1f).Build();
        var mask = new RasterImage(32, 32);
        new RasterCanvas(mask).FillPath(Rgba32.White, clip);

        var source = new RasterImage(40, 40, new Rgba32(250, 10, 10));
        var target = new RasterImage(32, 32, new Rgba32(10, 10, 250));

        new RasterCanvas(target).DrawImage(source, new Point(-4, -4), clip);

        var edge = 0;
        for (var y = 0; y < 32; y++)
        {
            for (var x = 0; x < 32; x++)
            {
                var coverage = mask[x, y].A;
                if (coverage == 0)
                {
                    target[x, y].ShouldBe(new Rgba32(10, 10, 250), $"uncovered pixel ({x}, {y})");
                }
                else if (coverage == 255)
                {
                    target[x, y].ShouldBe(new Rgba32(250, 10, 10), $"covered pixel ({x}, {y})");
                }
                else
                {
                    edge++;
                    var expectedRed = 10 + (240 * coverage / 255d);
                    ((double)target[x, y].R).ShouldBe(expectedRed, 1.01, $"edge pixel ({x}, {y})");
                }
            }
        }

        edge.ShouldBeGreaterThan(20);
    }

    [Fact]
    public void ClippedDrawImage_ClipOutsideTheSource_ChangesNothing()
    {
        var source = new RasterImage(5, 5, Rgba32.Black);
        var target = new RasterImage(20, 20, Rgba32.White);

        // 裁剪路径在目标坐标里，与源图贴上去的位置不相交。
        new RasterCanvas(target).DrawImage(source, new Point(0, 0), new PathBuilder().AddRectangle(new RectangleF(10, 10, 5, 5)).Build());

        target.GetPixelSpan().ToArray().ShouldAllBe(p => p == Rgba32.White);
    }

    [Fact]
    public void DrawImage_OntoItself_ReadsTheOriginalPixels()
    {
        var image = ProcessingSamples.Pattern(8, 8);
        var original = image.Clone();

        new RasterCanvas(image).DrawImage(image, new Point(1, 1));

        image[0, 0].ShouldBe(original[0, 0]);
        image[1, 1].ShouldBe(original[0, 0]);
        image[7, 7].ShouldBe(original[6, 6]);
    }

    [Fact]
    public void DrawImage_RejectsInvalidArguments()
    {
        var canvas = new RasterCanvas(new RasterImage(4, 4));
        var source = new RasterImage(2, 2);

        Should.Throw<ArgumentNullException>(() => canvas.DrawImage(null!, Point.Empty));
        Should.Throw<ArgumentNullException>(() => canvas.DrawImage(source, Point.Empty, null!));
        foreach (var opacity in new[] { -0.1f, 1.1f, float.NaN })
        {
            Should.Throw<ArgumentOutOfRangeException>(() => canvas.DrawImage(source, Point.Empty, opacity));
        }
    }
}
