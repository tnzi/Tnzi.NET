using System.Diagnostics;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 多块遮挡按行合并成不相交的区间：结果必须与逐块涂色完全相同，代价不随重叠的块数放大。
/// </summary>
public class RedactionSweepTests
{
    [Fact]
    public void RandomOverlappingRegions_MatchPaintingEachRegionInTurn()
    {
        var random = new Random(20261122);
        for (var round = 0; round < 50; round++)
        {
            var image = new RasterImage(37, 29, Rgba32.White);
            var regions = Enumerable.Range(0, random.Next(1, 12))
                .Select(_ => new Rectangle(random.Next(-10, 40), random.Next(-10, 32), random.Next(0, 25), random.Next(0, 25)))
                .ToArray();

            var swept = image.Redact(regions);

            var expected = image.Clone();
            foreach (var region in regions)
            {
                var clipped = Rectangle.Intersect(region, expected.Bounds);
                for (var y = clipped.Top; y < clipped.Bottom; y++)
                {
                    expected.GetRowSpan(y).Slice(clipped.Left, clipped.Width).Fill(Rgba32.Black);
                }
            }

            swept.GetPixelSpan().ToArray().ShouldBe(expected.GetPixelSpan().ToArray(), $"round {round}");
        }
    }

    [Fact]
    public void ManyOverlappingWholeImageRegions_CostTheSameAsOne()
    {
        var image = new RasterImage(2000, 2000, Rgba32.White);
        var regions = Enumerable.Repeat(image.Bounds, 256).ToArray();

        var watch = Stopwatch.StartNew();
        var result = image.Redact(regions);
        watch.Stop();

        result[1999, 1999].ShouldBe(Rgba32.Black);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(20));
    }

    [Fact]
    public void RegionsEntirelyOutsideTheImage_LeaveItUnchanged()
    {
        var image = new RasterImage(10, 10, Rgba32.White);

        var result = image.Redact([new Rectangle(20, 20, 5, 5), new Rectangle(-10, 0, 5, 5)]);

        result.GetPixelSpan().ToArray().ShouldAllBe(p => p == Rgba32.White);
    }

    [Fact]
    public void ARegionWhoseRightOrBottomEdgeOverflowsInt_IsStillPainted()
    {
        // X + Width 用 32 位算会溢出成负数，交集随之变成空矩形：「以为遮住了其实没有」，而且不报错。
        var image = new RasterImage(10, 10, Rgba32.White);

        var result = image.Redact([new Rectangle(5, 5, int.MaxValue, int.MaxValue)]);

        result[4, 4].ShouldBe(Rgba32.White);
        result[5, 5].ShouldBe(Rgba32.Black);
        result[9, 9].ShouldBe(Rgba32.Black);
    }

    [Fact]
    public void BlurRegion_WithAnEdgeThatOverflowsInt_StillBlursTheVisiblePart()
    {
        var image = new RasterImage(20, 20, Rgba32.White);
        for (var y = 0; y < 20; y++)
        {
            for (var x = y % 2; x < 20; x += 2)
            {
                image[x, y] = Rgba32.Black;
            }
        }

        var result = image.BlurRegion(new Rectangle(10, 0, int.MaxValue, int.MaxValue), 2f);

        result[2, 10].ShouldBe(image[2, 10]);
        result[15, 10].ShouldNotBe(image[15, 10]);
    }
}
