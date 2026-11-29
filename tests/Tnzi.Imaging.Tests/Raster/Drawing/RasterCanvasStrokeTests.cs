namespace Tnzi.Imaging.Tests;

/// <summary>
/// 描边：线宽与平头、闭合段、拐角圆角、重叠不加深、参数校验。
/// </summary>
public class RasterCanvasStrokeTests
{
    private static readonly Rgba32 Green = new(10, 180, 60);

    [Fact]
    public void HorizontalLineOfWidthTwo_CoversExactlyTwoRows()
    {
        var image = new RasterImage(14, 10);
        var original = image.Clone();

        new RasterCanvas(image).DrawLine(Green, 2, new PointF(2, 5), new PointF(10, 5));

        // 平头：不向两端多出半个线宽。
        CanvasAssert.ExactlyFilled(image, Rectangle.FromLTRB(2, 4, 10, 6), Green, original);
    }

    [Fact]
    public void VerticalLine_CoversExactlyItsColumns()
    {
        var image = new RasterImage(10, 10);
        var original = image.Clone();

        new RasterCanvas(image).DrawLine(Green, 4, new PointF(5, 9), new PointF(5, 1));

        CanvasAssert.ExactlyFilled(image, Rectangle.FromLTRB(3, 1, 7, 9), Green, original);
    }

    [Fact]
    public void DiagonalLine_CoversItsArea()
    {
        var image = new RasterImage(40, 40);

        new RasterCanvas(image).DrawLine(Rgba32.White, 3, new PointF(5, 5), new PointF(35, 30));

        var length = Math.Sqrt((30 * 30) + (25 * 25));
        CanvasAssert.TotalCoverage(image).ShouldBe(length * 3, 0.5);
    }

    [Fact]
    public void ClosedFigure_StrokesItsClosingSegment_OpenFigureDoesNot()
    {
        var closed = new PathBuilder().AddRectangle(new RectangleF(4, 4, 10, 8)).Build();
        var open = new PathBuilder()
            .MoveTo(new PointF(4, 4)).LineTo(new PointF(14, 4)).LineTo(new PointF(14, 12)).LineTo(new PointF(4, 12))
            .Build();

        var closedImage = new RasterImage(20, 16);
        new RasterCanvas(closedImage).StrokePath(Green, 2, closed);
        var openImage = new RasterImage(20, 16);
        new RasterCanvas(openImage).StrokePath(Green, 2, open);

        // 左边（x = 4 那一段）：闭合的有，开放的没有。
        closedImage[3, 8].ShouldBe(Green);
        closedImage[4, 8].ShouldBe(Green);
        openImage[3, 8].ShouldBe(Rgba32.Transparent);
        openImage[4, 8].ShouldBe(Rgba32.Transparent);

        // 其余三边两者一样，内部都是空的。
        closedImage[9, 3].ShouldBe(Green);
        openImage[9, 3].ShouldBe(Green);
        closedImage[9, 8].ShouldBe(Rgba32.Transparent);
    }

    [Fact]
    public void Corners_AreRound_AndOverlapsAreNotDarkened()
    {
        var translucent = new Rgba32(0, 0, 0, 100);
        var path = new PathBuilder()
            .MoveTo(new PointF(5, 30)).LineTo(new PointF(30, 30)).LineTo(new PointF(30, 5))
            .Build();
        var image = new RasterImage(40, 40, Rgba32.White);

        new RasterCanvas(image).StrokePath(translucent, 6, path);

        var straight = image[15, 30];
        straight.ShouldNotBe(Rgba32.White);

        // 拐角里两个四边形与圆角互相重叠：仍只混合一次。
        image[30, 30].ShouldBe(straight);
        image[31, 31].ShouldBe(straight);
        image[29, 29].ShouldBe(straight);

        // 外角是圆的：像素 (32, 32) 整个落在斜接角的正方形里，但离顶点最近的那个角也有 2√2 ≈ 2.83，
        // 半径 3 的圆只擦到它的一小块；斜接角会把它涂满（与直段同色）。
        image[32, 32].R.ShouldBeGreaterThan((byte)240);

        // 开放折线两端平头：起点之前不画。
        image[4, 30].ShouldBe(Rgba32.White);
        image[5, 30].ShouldBe(straight);
    }

    [Fact]
    public void RoundJoin_CoverageMatchesTheArcArea()
    {
        // 直角拐弯的描边面积 = 两段 40×w 的长方形 - 它们在拐角内侧重叠的 (w/2)² 正方形 + 外侧半径 w/2 的四分之一圆。
        const float width = 8;
        var path = new PathBuilder().MoveTo(new PointF(10, 50)).LineTo(new PointF(50, 50)).LineTo(new PointF(50, 10)).Build();
        var image = new RasterImage(64, 64);

        new RasterCanvas(image).StrokePath(Rgba32.White, width, path);

        var expected = (2 * 40 * width) - ((width / 2) * (width / 2)) + (Math.PI * (width / 2) * (width / 2) / 4);
        CanvasAssert.TotalCoverage(image).ShouldBe(expected, 0.5);
    }

    [Fact]
    public void SharpReversal_GetsARoundEnd_WithoutHoles()
    {
        var path = new PathBuilder().MoveTo(new PointF(5, 20)).LineTo(new PointF(30, 20)).LineTo(new PointF(10, 20)).Build();
        var image = new RasterImage(40, 40);

        new RasterCanvas(image).StrokePath(Rgba32.White, 6, path);

        image[20, 20].ShouldBe(Rgba32.White);
        image[31, 20].ShouldBe(Rgba32.White);
        image[34, 20].ShouldBe(Rgba32.Transparent);
    }

    [Fact]
    public void ZeroLengthLine_DrawsNothing()
    {
        var image = new RasterImage(10, 10);

        new RasterCanvas(image).DrawLine(Green, 3, new PointF(5, 5), new PointF(5, 5));

        image.GetPixelSpan().ToArray().ShouldAllBe(p => p == Rgba32.Transparent);
    }

    [Fact]
    public void LinePartlyOutside_DrawsTheVisiblePart()
    {
        var image = new RasterImage(10, 10);
        var original = image.Clone();

        new RasterCanvas(image).DrawLine(Green, 2, new PointF(-20, 1), new PointF(4, 1));

        CanvasAssert.ExactlyFilled(image, Rectangle.FromLTRB(0, 0, 4, 2), Green, original);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void InvalidWidth_Throws(float width)
    {
        var canvas = new RasterCanvas(new RasterImage(10, 10));
        var path = new PathBuilder().AddRectangle(new RectangleF(1, 1, 3, 3)).Build();

        Should.Throw<ArgumentOutOfRangeException>(() => canvas.StrokePath(Green, width, path));
        Should.Throw<ArgumentOutOfRangeException>(() => canvas.DrawLine(Green, width, new PointF(1, 1), new PointF(5, 5)));
    }

    [Fact]
    public void HugeWidth_IsBoundedByTheImage()
    {
        var image = new RasterImage(50, 50);

        new RasterCanvas(image).StrokePath(Green, 1e30f, new PathBuilder().AddRectangle(new RectangleF(10, 10, 5, 5)).Build());

        image.GetPixelSpan().ToArray().ShouldAllBe(p => p == Green);
    }
}
