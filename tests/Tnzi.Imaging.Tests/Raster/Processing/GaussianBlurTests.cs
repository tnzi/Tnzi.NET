using System.Diagnostics;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 高斯模糊：常数不变、选区内外的隔离、核比选区大时不抛、预乘 alpha、sigma 上限、与 ImageMagick 的一致程度。
/// </summary>
public class GaussianBlurTests
{
    [Theory]
    [InlineData(0.3f)]
    [InlineData(1.5f)]
    [InlineData(12f)]
    public void ConstantImage_StaysConstant(float sigma)
    {
        var color = new Rgba32(13, 250, 77, 140);
        var source = new RasterImage(31, 23, color);

        RasterProcessing.GaussianBlur(source, sigma).GetPixelSpan().ToArray().ShouldAllBe(p => p == color);
        RasterProcessing.GaussianBlur(source, sigma, new Rectangle(3, 4, 20, 9)).GetPixelSpan().ToArray().ShouldAllBe(p => p == color);
    }

    [Fact]
    public void Region_LeavesOutsidePixelsIdentical_AndNeverSamplesOutside()
    {
        // 选区里是同一个颜色，选区外是每个像素都不同的图案。若卷积越过选区取样，
        // 选区边缘就会被图案染色；若写出了选区，选区外就会变。
        var source = ProcessingSamples.Pattern(40, 30);
        var region = new Rectangle(7, 5, 21, 16);
        var inside = new Rgba32(90, 60, 30);
        for (var y = region.Top; y < region.Bottom; y++)
        {
            for (var x = region.Left; x < region.Right; x++)
            {
                source[x, y] = inside;
            }
        }

        var result = RasterProcessing.GaussianBlur(source, 5f, region);

        for (var y = 0; y < 30; y++)
        {
            for (var x = 0; x < 40; x++)
            {
                result[x, y].ShouldBe(region.Contains(x, y) ? inside : source[x, y], $"pixel ({x}, {y})");
            }
        }
    }

    [Fact]
    public void SigmaMuchLargerThanTheRegion_DoesNotThrow_AndStillBlurs()
    {
        var source = ProcessingSamples.Pattern(60, 60);
        var region = new Rectangle(20, 20, 20, 20);

        var result = RasterProcessing.GaussianBlur(source, 12f, region);

        // 核半径 36 远大于 20×20 的选区：越界取样夹到选区边缘，选区里变得接近均匀。
        var changed = 0;
        for (var y = region.Top; y < region.Bottom; y++)
        {
            for (var x = region.Left; x < region.Right; x++)
            {
                changed += result[x, y] != source[x, y] ? 1 : 0;
            }
        }

        changed.ShouldBeGreaterThan(300);
        var spread = Spread(result, region);
        spread.ShouldBeLessThan(Spread(source, region) / 3);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 7)]
    [InlineData(3, 2)]
    public void TinyRegions_Work(int width, int height)
    {
        var source = ProcessingSamples.Pattern(10, 10);

        var result = RasterProcessing.GaussianBlur(source, 12f, new Rectangle(4, 2, width, height));

        result.Width.ShouldBe(10);
    }

    [Fact]
    public void EmptyRegion_ReturnsAnUnchangedCopy()
    {
        var source = ProcessingSamples.Pattern(10, 10);

        var result = RasterProcessing.GaussianBlur(source, 3f, new Rectangle(4, 4, 0, 3));

        result.ShouldNotBeSameAs(source);
        result.GetPixelSpan().ToArray().ShouldBe(source.GetPixelSpan().ToArray());
    }

    [Fact]
    public void TransparentPixels_DoNotBleedTheirColor()
    {
        var source = new RasterImage(24, 6);
        for (var y = 0; y < 6; y++)
        {
            for (var x = 0; x < 24; x++)
            {
                source[x, y] = x < 12 ? new Rgba32(255, 0, 255, 0) : new Rgba32(0, 200, 0);
            }
        }

        var result = RasterProcessing.GaussianBlur(source, 3f);

        var partial = 0;
        foreach (var p in result.GetPixelSpan().ToArray())
        {
            if (p.A > 0)
            {
                p.ShouldBe(p with { R = 0, G = 200, B = 0 });
                partial += p.A < 255 ? 1 : 0;
            }
        }

        partial.ShouldBeGreaterThan(0, "the alpha edge should have been softened");
    }

    [Fact]
    public void SinglePoint_SpreadsSymmetrically()
    {
        var source = new RasterImage(21, 21, Rgba32.Black);
        source[10, 10] = Rgba32.White;

        var result = RasterProcessing.GaussianBlur(source, 1.5f);

        result[10, 10].R.ShouldBeGreaterThan(result[11, 10].R);
        result[11, 10].R.ShouldBeGreaterThan(result[12, 10].R);
        result[9, 10].ShouldBe(result[11, 10]);
        result[10, 9].ShouldBe(result[10, 11]);
        result[8, 12].ShouldBe(result[12, 8]);
    }

    [Fact]
    public void HugeSigma_IsCapped_AndCompletesQuickly()
    {
        var source = ProcessingSamples.Pattern(300, 200);

        var watch = Stopwatch.StartNew();
        var result = RasterProcessing.GaussianBlur(source, 1e30f);
        watch.Stop();

        result.Width.ShouldBe(300);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void Blur_DoesNotModifyTheInput()
    {
        var source = ProcessingSamples.Pattern(25, 19, alpha: 77);
        var before = source.GetPixelSpan().ToArray();

        RasterProcessing.GaussianBlur(source, 2f);
        RasterProcessing.GaussianBlur(source, 4f, new Rectangle(2, 3, 10, 10));

        source.GetPixelSpan().ToArray().ShouldBe(before);
    }

    [Fact]
    public void Blur_RejectsInvalidArguments()
    {
        var source = new RasterImage(10, 10);

        Should.Throw<ArgumentNullException>(() => RasterProcessing.GaussianBlur(null!, 1f));
        foreach (var sigma in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
        {
            Should.Throw<ArgumentOutOfRangeException>(() => RasterProcessing.GaussianBlur(source, sigma));
        }

        Should.Throw<ArgumentOutOfRangeException>(() => RasterProcessing.GaussianBlur(source, 1f, new Rectangle(-1, 0, 5, 5)));
        Should.Throw<ArgumentOutOfRangeException>(() => RasterProcessing.GaussianBlur(source, 1f, new Rectangle(6, 0, 5, 5)));
        Should.Throw<ArgumentOutOfRangeException>(() => RasterProcessing.GaussianBlur(source, 1f, new Rectangle(1, 1, 3, -2)));
        Should.Throw<ArgumentOutOfRangeException>(() => RasterProcessing.GaussianBlur(source, 1f, new Rectangle(5, 0, int.MaxValue, 5)));
    }

    [Theory]
    [InlineData(2f, "gaussian-sigma2.rgba", 2, 50)]
    [InlineData(4f, "gaussian-sigma4.rgba", 6, 45)]
    [InlineData(12f, "gaussian-sigma12.rgba", 6, 45)]
    public void MatchesImageMagickGaussianBlur(float sigma, string reference, int maxChannelError, double minPsnr)
    {
        var result = RasterProcessing.GaussianBlur(ProcessingSamples.FixtureInput(), sigma);

        // σ = 2 走精确核：与 ImageMagick 只差 16 位中间精度带来的一两级。
        // σ ≥ 3 走三次盒式近似：核形状与有效 σ（低约 0.17 像素）的差异在硬边旁边多出几级。
        RasterAssert.CloseToReference(
            result, ProcessingSamples.ReadAsset(reference), ProcessingSamples.FixtureWidth, ProcessingSamples.FixtureHeight, maxChannelError, minPsnr);
    }

    [Fact]
    public void MultipleRegions_AreBlurredOnOneCopy_AndOutsidePixelsStayIdentical()
    {
        var source = ProcessingSamples.Pattern(60, 50);
        var before = source.GetPixelSpan().ToArray();
        Rectangle[] regions = [new(2, 3, 15, 12), new(30, 20, 25, 25), new(0, 0, 0, 10), new(40, 2, 6, 6)];

        var result = RasterProcessing.GaussianBlur(source, 6f, regions);

        source.GetPixelSpan().ToArray().ShouldBe(before);
        for (var y = 0; y < 50; y++)
        {
            for (var x = 0; x < 60; x++)
            {
                if (!regions.Any(r => r.Contains(x, y)))
                {
                    result[x, y].ShouldBe(source[x, y], $"pixel ({x}, {y})");
                }
            }
        }

        // 每个矩形的结果与单独模糊这个矩形相同（矩形互不重叠）。
        foreach (var region in regions.Where(r => r.Width > 0))
        {
            var alone = RasterProcessing.GaussianBlur(source, 6f, region);
            for (var y = region.Top; y < region.Bottom; y++)
            {
                for (var x = region.Left; x < region.Right; x++)
                {
                    result[x, y].ShouldBe(alone[x, y], $"pixel ({x}, {y})");
                }
            }
        }
    }

    [Fact]
    public void OverlappingRegions_AreAppliedInOrder()
    {
        var source = ProcessingSamples.Pattern(40, 40);
        var first = new Rectangle(5, 5, 20, 20);
        var second = new Rectangle(15, 15, 20, 20);

        var together = RasterProcessing.GaussianBlur(source, 2f, [first, second]);
        var chained = RasterProcessing.GaussianBlur(RasterProcessing.GaussianBlur(source, 2f, first), 2f, second);

        together.GetPixelSpan().ToArray().ShouldBe(chained.GetPixelSpan().ToArray());
    }

    [Fact]
    public void MultipleRegions_RejectsAnyRegionOutsideTheImage_BeforeDoingAnyWork()
    {
        var source = new RasterImage(10, 10);

        Should.Throw<ArgumentNullException>(() => RasterProcessing.GaussianBlur(source, 1f, (IReadOnlyList<Rectangle>)null!));
        Should.Throw<ArgumentOutOfRangeException>(() => RasterProcessing.GaussianBlur(source, 1f, [new Rectangle(0, 0, 5, 5), new Rectangle(8, 8, 5, 5)]));
        RasterProcessing.GaussianBlur(source, 1f, []).GetPixelSpan().ToArray().ShouldBe(source.GetPixelSpan().ToArray());
    }

    [Theory]
    [InlineData(1.5f)]
    [InlineData(12f)]
    public void Blur_HonoursCancellation(float sigma)
    {
        var source = ProcessingSamples.Pattern(64, 64);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Should.Throw<OperationCanceledException>(() => RasterProcessing.GaussianBlur(source, sigma, (Rectangle?)null, cancelled.Token));
        Should.Throw<OperationCanceledException>(() => RasterProcessing.GaussianBlur(source, sigma, [new Rectangle(4, 4, 20, 20)], cancelled.Token));
    }

    [Fact]
    public void Blur_OnAOnePixelWideImage_IsBoundedAndKeepsTheColumn()
    {
        // 盒式近似的纵向流式滤波只保留几个盒宽的行：一列几十万像素也只用很少的内存。
        var source = new RasterImage(1, 400_000, new Rgba32(10, 20, 30));
        source[0, 0] = Rgba32.White;

        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var result = RasterProcessing.GaussianBlur(source, 64f);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        result[0, 399_999].ShouldBe(new Rgba32(10, 20, 30));
        result[0, 0].R.ShouldBeGreaterThan((byte)10);
        allocated.ShouldBeLessThan((400_000 * 4) + (1 << 20), "one copy of the image plus small buffers");
    }

    [Theory]
    [InlineData(10f, 1, 4)]
    [InlineData(64f, 1, 4)]
    [InlineData(2f, 2, 48)]
    public void Blur_OnAOnePixelHighImage_UsesMemoryIndependentOfTheWidth(float sigma, int imageCopies, int bufferMegabytes)
    {
        // 横向的缓冲若随行宽分配，一张 400 万 × 1 的图光是浮点整行缓冲就是 64～128 MB，图本身才 16 MB：
        // 内存取决于宽高比而不是像素数。现在盒式近似只多出图的一份副本加几个固定大小的分段缓冲；
        // 精确核（sigma < 3）多出结果与取样两份副本，加上按预算定宽的列带缓冲（权重表 16 MB 封顶）。
        const int Width = 4_000_000;
        var source = new RasterImage(Width, 1, new Rgba32(10, 20, 30));
        source[0, 0] = Rgba32.White;

        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var result = RasterProcessing.GaussianBlur(source, sigma);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        result[Width - 1, 0].ShouldBe(new Rgba32(10, 20, 30));
        result[0, 0].R.ShouldBeGreaterThan((byte)10);
        allocated.ShouldBeLessThan((imageCopies * Width * 4L) + ((long)bufferMegabytes << 20), "image copies plus buffers whose size does not grow with the width");
    }

    /// <summary>选区里红色通道的最大值与最小值之差。</summary>
    private static int Spread(RasterImage image, Rectangle region)
    {
        int min = 255, max = 0;
        for (var y = region.Top; y < region.Bottom; y++)
        {
            for (var x = region.Left; x < region.Right; x++)
            {
                min = Math.Min(min, image[x, y].R);
                max = Math.Max(max, image[x, y].R);
            }
        }

        return max - min;
    }
}
