using System.Diagnostics;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 填充：像素对齐的精确性、抗锯齿覆盖率、非零环绕、裁剪到图内、巨大坐标的开销。
/// </summary>
public class RasterCanvasFillTests
{
    private static readonly Rgba32 Red = new(220, 30, 40);

    [Fact]
    public void PixelAlignedRectangle_FillsExactlyThosePixels()
    {
        var image = new RasterImage(12, 10);
        var original = image.Clone();

        new RasterCanvas(image).FillRectangle(Red, new RectangleF(2, 3, 5, 4));

        CanvasAssert.ExactlyFilled(image, new Rectangle(2, 3, 5, 4), Red, original);
    }

    [Fact]
    public void PixelAlignedPath_FillsExactlyThosePixels_InEitherDirection()
    {
        var clockwise = new PathBuilder().AddRectangle(new RectangleF(1, 2, 6, 3)).Build();
        var counterClockwise = new PathBuilder()
            .MoveTo(new PointF(1, 2)).LineTo(new PointF(1, 5)).LineTo(new PointF(7, 5)).LineTo(new PointF(7, 2)).CloseFigure()
            .Build();

        foreach (var path in new[] { clockwise, counterClockwise })
        {
            var image = new RasterImage(10, 8, Rgba32.White);
            var original = image.Clone();

            new RasterCanvas(image).FillPath(Red, path);

            CanvasAssert.ExactlyFilled(image, new Rectangle(1, 2, 6, 3), Red, original);
        }
    }

    [Fact]
    public void HalfPixelOffsetEdge_GivesHalfCoverage()
    {
        var image = new RasterImage(10, 4);

        new RasterCanvas(image).FillRectangle(Rgba32.Black, RectangleF.FromLTRB(2.5f, 0, 6, 4));

        for (var y = 0; y < 4; y++)
        {
            image[1, y].ShouldBe(Rgba32.Transparent);
            image[2, y].ShouldBe(new Rgba32(0, 0, 0, 128));
            image[3, y].ShouldBe(Rgba32.Black);
            image[5, y].ShouldBe(Rgba32.Black);
            image[6, y].ShouldBe(Rgba32.Transparent);
        }

        // 不透明底上：半覆盖的黑色把白色压到 127.5，四舍五入为 128。
        var onWhite = new RasterImage(10, 1, Rgba32.White);
        new RasterCanvas(onWhite).FillRectangle(Rgba32.Black, RectangleF.FromLTRB(2, 0, 6.5f, 1));
        onWhite[6, 0].ShouldBe(new Rgba32(128, 128, 128));
    }

    [Fact]
    public void Circle_TotalCoverage_MatchesItsArea()
    {
        const float radius = 20f;
        var path = new PathBuilder(0.02f).AddEllipse(new PointF(32.3f, 31.7f), radius, radius).Build();
        var image = new RasterImage(64, 64);

        new RasterCanvas(image).FillPath(Rgba32.White, path);

        var coverage = CanvasAssert.TotalCoverage(image);
        coverage.ShouldBe(Math.PI * radius * radius, Math.PI * radius * radius * 0.01);

        // 对展平后的那个多边形，覆盖率之和与它的精确面积只差 8 位 alpha 的取整误差。
        coverage.ShouldBe(CanvasAssert.PolygonArea(path.Figures[0].Points), 0.5);
    }

    [Fact]
    public void Ring_WithAReversedInnerContour_LeavesTheHoleEmpty()
    {
        var center = new PointF(30, 30);
        var path = new PathBuilder()
            .AddEllipse(center, 25, 25)
            .AddArc(center, 12, 12, 0, 0, -360).CloseFigure()
            .Build();
        var image = new RasterImage(60, 60);

        new RasterCanvas(image).FillPath(Red, path);

        for (var y = 0; y < 60; y++)
        {
            for (var x = 0; x < 60; x++)
            {
                var distance = Math.Sqrt(Math.Pow(x + 0.5 - 30, 2) + Math.Pow(y + 0.5 - 30, 2));
                if (distance < 11)
                {
                    image[x, y].ShouldBe(Rgba32.Transparent, $"hole pixel ({x}, {y})");
                }
                else if (distance > 13 && distance < 24)
                {
                    image[x, y].ShouldBe(Red, $"ring pixel ({x}, {y})");
                }
                else if (distance > 26)
                {
                    image[x, y].ShouldBe(Rgba32.Transparent, $"outside pixel ({x}, {y})");
                }
            }
        }
    }

    [Fact]
    public void SameDirectionInnerContour_IsFilled_UnderTheNonZeroRule()
    {
        var center = new PointF(30, 30);
        var path = new PathBuilder().AddEllipse(center, 25, 25).AddEllipse(center, 12, 12).Build();
        var image = new RasterImage(60, 60);

        new RasterCanvas(image).FillPath(Red, path);

        image[30, 30].ShouldBe(Red);
        image[30, 20].ShouldBe(Red);
    }

    [Fact]
    public void OverlappingSameDirectionSquares_GiveFullCoverage_NotMore()
    {
        var translucent = new Rgba32(0, 0, 255, 128);
        var path = new PathBuilder()
            .AddRectangle(new RectangleF(2, 2, 10, 10))
            .AddRectangle(new RectangleF(6.5f, 6.5f, 10, 10))
            .Build();
        var image = new RasterImage(20, 20, Rgba32.White);

        new RasterCanvas(image).FillPath(translucent, path);

        var once = image[3, 3];
        once.ShouldNotBe(Rgba32.White);
        image[8, 8].ShouldBe(once, "the overlap is blended once, like any other covered pixel");
        image[14, 14].ShouldBe(once);

        // 半覆盖的边缘落在另一个正方形里面：1 + 0.5 夹到 1，仍是满覆盖。
        image[6, 8].ShouldBe(once);
        image[8, 6].ShouldBe(once);
    }

    [Fact]
    public void OpenFigure_IsFilledAsIfClosed()
    {
        var open = new PathBuilder().MoveTo(new PointF(0, 0)).LineTo(new PointF(8, 0)).LineTo(new PointF(8, 8)).Build();
        open.Figures[0].IsClosed.ShouldBeFalse();
        var image = new RasterImage(8, 8);

        new RasterCanvas(image).FillPath(Rgba32.White, open);

        // 直角三角形的一半：对角线以上满覆盖，对角线上半覆盖，以下为空。
        image[6, 1].ShouldBe(Rgba32.White);
        image[3, 3].A.ShouldBe((byte)128);
        image[1, 6].ShouldBe(Rgba32.Transparent);
        CanvasAssert.TotalCoverage(image).ShouldBe(32, 0.1);
    }

    [Fact]
    public void ShapesPartlyOutsideTheImage_FillOnlyTheVisiblePart()
    {
        var image = new RasterImage(10, 8);
        var original = image.Clone();
        var canvas = new RasterCanvas(image);

        canvas.FillRectangle(Red, RectangleF.FromLTRB(-5, -5, 3, 3));
        canvas.FillRectangle(Red, RectangleF.FromLTRB(8, 5, 100, 50));

        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 10; x++)
            {
                var inside = (x < 3 && y < 3) || (x >= 8 && y >= 5);
                image[x, y].ShouldBe(inside ? Red : original[x, y], $"pixel ({x}, {y})");
            }
        }
    }

    [Fact]
    public void ShapeExtendingFarToTheLeft_StillCoversWhatIsInside()
    {
        // 左侧的边都在图外：投影到图的左边界后，它们对图内像素的环绕数贡献不变。
        var path = new PathBuilder()
            .MoveTo(new PointF(-500, -300)).LineTo(new PointF(4, -300)).LineTo(new PointF(4, 2.5f)).LineTo(new PointF(-80, 400))
            .CloseFigure()
            .Build();
        var image = new RasterImage(10, 6);

        new RasterCanvas(image).FillPath(Rgba32.White, path);

        image[0, 0].ShouldBe(Rgba32.White);
        image[3, 1].ShouldBe(Rgba32.White);
        image[4, 1].ShouldBe(Rgba32.Transparent);
        image[0, 5].ShouldBe(Rgba32.White);
    }

    [Fact]
    public void ShapesEntirelyOutsideTheImage_ChangeNothing()
    {
        var image = new RasterImage(10, 10, Rgba32.White);
        var canvas = new RasterCanvas(image);

        canvas.FillRectangle(Red, new RectangleF(-50, 2, 40, 5));
        canvas.FillRectangle(Red, new RectangleF(11, 2, 40, 5));
        canvas.FillPath(Red, new PathBuilder().AddEllipse(new PointF(5, -30), 10, 10).Build());
        canvas.FillPath(Red, VectorPath.Empty);
        canvas.FillRectangle(Red, new RectangleF(3, 3, 0, 4));

        image.GetPixelSpan().ToArray().ShouldAllBe(p => p == Rgba32.White);
    }

    [Fact]
    public void HugeCoordinates_CompleteQuickly_AndCoverExactly()
    {
        var huge = new PathBuilder()
            .MoveTo(new PointF(-1e7f, -1e7f)).LineTo(new PointF(1e7f, -1.2e7f)).LineTo(new PointF(1.3e7f, 1e7f)).LineTo(new PointF(-1e7f, 1e7f))
            .CloseFigure()
            .Build();
        var farAway = new PathBuilder().AddEllipse(new PointF(5e6f, 5e6f), 1e6f, 1e6f).Build();
        var image = new RasterImage(300, 200);
        var canvas = new RasterCanvas(image);

        var watch = Stopwatch.StartNew();
        canvas.FillPath(Rgba32.Black, farAway);
        image.GetPixelSpan().ToArray().ShouldAllBe(p => p == Rgba32.Transparent);
        canvas.FillPath(Red, huge);
        canvas.StrokePath(Rgba32.White, 2, new PathBuilder().MoveTo(new PointF(-1e7f, 100)).LineTo(new PointF(1e7f, 100)).Build());
        watch.Stop();

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(20));
        for (var y = 0; y < 200; y++)
        {
            for (var x = 0; x < 300; x++)
            {
                image[x, y].ShouldBe(y is 99 or 100 ? Rgba32.White : Red, $"pixel ({x}, {y})");
            }
        }
    }

    [Fact]
    public void LargePolygon_FillsCompletely()
    {
        // 1000 个顶点、覆盖大半张图的星形：所有中心在形状内的像素都被盖到。
        var builder = new PathBuilder();
        for (var i = 0; i < 1000; i++)
        {
            var angle = i * 2 * Math.PI / 1000;
            var radius = 90 + (8 * Math.Sin(angle * 37));
            var point = new PointF((float)(100 + (radius * Math.Cos(angle))), (float)(100 + (radius * Math.Sin(angle))));
            builder.LineTo(point);
        }

        var path = builder.CloseFigure().Build();
        var image = new RasterImage(200, 200);

        new RasterCanvas(image).FillPath(Rgba32.White, path);

        CanvasAssert.TotalCoverage(image).ShouldBe(CanvasAssert.PolygonArea(path.Figures[0].Points), 1);
        image[100, 100].ShouldBe(Rgba32.White);
        image[0, 0].ShouldBe(Rgba32.Transparent);
    }

    [Fact]
    public void Clear_OverwritesEveryPixel()
    {
        var image = ProcessingSamples.Pattern(7, 5, alpha: 200);

        new RasterCanvas(image).Clear(new Rgba32(1, 2, 3, 4));

        image.GetPixelSpan().ToArray().ShouldAllBe(p => p == new Rgba32(1, 2, 3, 4));
    }

    [Fact]
    public void Fill_RejectsNonFiniteGeometry()
    {
        var canvas = new RasterCanvas(new RasterImage(10, 10));
        var broken = new PathBuilder().AddRectangle(new RectangleF(1, 1, 3, 3)).Build().Transform(new Matrix3x2(float.NaN, 0, 0, 1, 0, 0));

        Should.Throw<ArgumentException>(() => canvas.FillPath(Red, broken));
        Should.Throw<ArgumentException>(() => canvas.FillRectangle(Red, new RectangleF(float.NaN, 0, 3, 3)));
        Should.Throw<ArgumentException>(() => canvas.FillRectangle(Red, new RectangleF(0, 0, float.PositiveInfinity, 3)));
        Should.Throw<ArgumentNullException>(() => canvas.FillPath(Red, null!));
        Should.Throw<ArgumentNullException>(() => canvas.FillPath((Brush)null!, VectorPath.Empty));
        Should.Throw<ArgumentNullException>(() => new RasterCanvas(null!));
    }
}
