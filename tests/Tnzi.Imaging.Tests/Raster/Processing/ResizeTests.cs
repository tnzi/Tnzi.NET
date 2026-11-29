namespace Tnzi.Imaging.Tests;

/// <summary>
/// 缩放：常数不变、最近邻的块复制、抗锯齿缩小、Catmull-Rom 的范围与单调性、预乘 alpha、与 ImageMagick 的一致程度。
/// </summary>
public class ResizeTests
{
    [Theory]
    [InlineData(ResamplingFilter.Bicubic, 7, 5)]
    [InlineData(ResamplingFilter.Bicubic, 61, 47)]
    [InlineData(ResamplingFilter.NearestNeighbor, 7, 5)]
    [InlineData(ResamplingFilter.NearestNeighbor, 61, 47)]
    public void ConstantImage_StaysConstant_UpAndDown(ResamplingFilter filter, int width, int height)
    {
        var color = new Rgba32(200, 17, 90, 128);
        var source = new RasterImage(23, 19, color);

        var result = RasterProcessing.Resize(source, width, height, filter);

        result.Width.ShouldBe(width);
        result.Height.ShouldBe(height);
        result.GetPixelSpan().ToArray().ShouldAllBe(p => p == color);
    }

    [Fact]
    public void NearestNeighbor_IntegerUpscale_ReplicatesEachPixelIntoAnExactBlock()
    {
        var source = ProcessingSamples.Pattern(13, 9);

        var result = RasterProcessing.Resize(source, 39, 27, ResamplingFilter.NearestNeighbor);

        for (var y = 0; y < 27; y++)
        {
            for (var x = 0; x < 39; x++)
            {
                result[x, y].ShouldBe(source[x / 3, y / 3], $"output ({x}, {y})");
            }
        }
    }

    [Fact]
    public void NearestNeighbor_Downscale_PicksTheSourcePixelNearestToEachCenter()
    {
        var source = ProcessingSamples.Pattern(9, 6);

        var result = RasterProcessing.Resize(source, 3, 2, ResamplingFilter.NearestNeighbor);

        // 输出像素 i 的中心映射到源坐标 (i + 0.5)·3，即 1.5、4.5、7.5 → 取第 1、4、7 列。
        result[0, 0].ShouldBe(source[1, 1]);
        result[1, 0].ShouldBe(source[4, 1]);
        result[2, 1].ShouldBe(source[7, 4]);
    }

    [Fact]
    public void Bicubic_DownscalingAOnePixelCheckerboardByTwo_GivesMidGray()
    {
        var source = ProcessingSamples.Checkerboard(64, 64);

        var result = RasterProcessing.Resize(source, 32, 32);

        // 内部：核按 2 倍拉宽后，关于每个输出中心对称的取样点两两一黑一白，结果是 127.5 附近。
        for (var y = 2; y < 30; y++)
        {
            for (var x = 2; x < 30; x++)
            {
                var p = result[x, y];
                p.R.ShouldBeInRange((byte)127, (byte)128);
                p.G.ShouldBe(p.R);
                p.B.ShouldBe(p.R);
                p.A.ShouldBe((byte)255);
            }
        }

        // 边缘：越界的取样点夹到边缘像素，对称性被打破，但仍是灰色而不是黑白交替（没有混叠）。
        foreach (var p in result.GetPixelSpan().ToArray())
        {
            p.R.ShouldBeInRange((byte)96, (byte)160);
        }
    }

    [Fact]
    public void Bicubic_OnASmoothGradient_StaysInRangeAndMonotonic()
    {
        var source = new RasterImage(40, 3);
        for (var x = 0; x < 40; x++)
        {
            for (var y = 0; y < 3; y++)
            {
                source[x, y] = new Rgba32((byte)(x * 255 / 39), 0, 0);
            }
        }

        foreach (var width in new[] { 13, 40 * 3 + 7 })
        {
            var result = RasterProcessing.Resize(source, width, 3);
            var previous = -1;
            for (var x = 0; x < width; x++)
            {
                int value = result[x, 1].R;
                value.ShouldBeGreaterThanOrEqualTo(previous, $"column {x} of {width}");
                previous = value;
            }

            result[0, 1].R.ShouldBeLessThanOrEqualTo((byte)12);
            result[width - 1, 1].R.ShouldBeGreaterThanOrEqualTo((byte)243);
        }
    }

    [Fact]
    public void Bicubic_OvershootAtAHardEdge_IsClampedNotWrapped()
    {
        // 黑白硬边放大：Catmull-Rom 的负瓣在边缘两侧各有一点过冲，必须夹到 0 / 255，不能回绕成 255 / 0。
        var source = new RasterImage(8, 1);
        for (var x = 0; x < 8; x++)
        {
            source[x, 0] = x < 4 ? Rgba32.Black : Rgba32.White;
        }

        var result = RasterProcessing.Resize(source, 64, 1);

        for (var x = 0; x < 28; x++)
        {
            result[x, 0].R.ShouldBe((byte)0, $"column {x}");
        }

        for (var x = 36; x < 64; x++)
        {
            result[x, 0].R.ShouldBe((byte)255, $"column {x}");
        }
    }

    [Fact]
    public void Bicubic_TransparentPixels_DoNotBleedTheirColor()
    {
        // 左半边全透明但颜色是纯红，右半边不透明的绿。不预乘的话红色会渗进结果里的绿色像素。
        var source = new RasterImage(16, 4);
        for (var y = 0; y < 4; y++)
        {
            for (var x = 0; x < 16; x++)
            {
                source[x, y] = x < 8 ? new Rgba32(255, 0, 0, 0) : new Rgba32(0, 255, 0);
            }
        }

        foreach (var width in new[] { 5, 37 })
        {
            var result = RasterProcessing.Resize(source, width, 4);
            foreach (var p in result.GetPixelSpan().ToArray())
            {
                if (p.A > 0)
                {
                    p.R.ShouldBe((byte)0);
                    p.G.ShouldBe((byte)255);
                    p.B.ShouldBe((byte)0);
                }
            }
        }
    }

    [Fact]
    public void Bicubic_ExtremeAspectChange_SplitsIntoColumnStripsWithoutMixingColumns()
    {
        // 整列缩成 1 行：纵向窗口是整整 1500 行，环形缓冲按 32 MB 切成两条列带。
        // 每列是一种常数颜色，所以每个输出像素必须恰好是它那一列的颜色：条带接缝处错一列就会露馅。
        const int width = 2600;
        var source = new RasterImage(width, 1500);
        for (var y = 0; y < source.Height; y++)
        {
            var row = source.GetRowSpan(y);
            for (var x = 0; x < width; x++)
            {
                row[x] = ColumnColor(x);
            }
        }

        var result = RasterProcessing.Resize(source, width, 1);

        for (var x = 0; x < width; x++)
        {
            result[x, 0].ShouldBe(ColumnColor(x), $"column {x}");
        }

        static Rgba32 ColumnColor(int x) => new((byte)(x % 256), (byte)(x / 256 * 20), 7);
    }

    [Theory]
    [InlineData(1, 4_000_000, 1, 10)]
    [InlineData(1, 4_000_000, 1, 1)]
    [InlineData(4_000_000, 1, 10, 1)]
    [InlineData(1, 4_000_000, 1, 300_000)]
    public void ExtremeReduction_OfAThinImage_UsesBoundedMemory(int sourceWidth, int sourceHeight, int width, int height)
    {
        // 窗口长度约为 4 倍的缩小倍数：不先做块平均的话，1×400 万缩到 1×10，纵向窗口是 160 万行，
        // 权重与环形缓冲是图本身的好几倍。现在额外内存只是块平均后的小图和常数大小的缓冲。
        var source = new RasterImage(sourceWidth, sourceHeight, new Rgba32(10, 200, 30, 180));

        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var result = RasterProcessing.Resize(source, width, height);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        result.GetPixelSpan().ToArray().ShouldAllBe(p => p == new Rgba32(10, 200, 30, 180));
        allocated.ShouldBeLessThan((sourceWidth * sourceHeight) + (8L << 20));
    }

    [Theory]
    [InlineData(4_000_000, 2_000_000)]
    [InlineData(4_000_000, 8_000_000)]
    public void Resize_OfAOnePixelHighImage_UsesMemoryIndependentOfTheWidth(int sourceWidth, int width)
    {
        // 横向卷积的预乘缓冲若按整个源行分配，400 万 × 1 的源就是 64 MB，图本身才 16 MB。
        // 现在它只装一条列带用到的那段源行；环形缓冲、权重表与它都由固定预算定宽（合计约 50 MB 封顶），
        // 与源有多宽无关。
        var source = new RasterImage(sourceWidth, 1, new Rgba32(10, 200, 30, 180));

        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var result = RasterProcessing.Resize(source, width, 1);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        result.Width.ShouldBe(width);
        result[width - 1, 0].ShouldBe(new Rgba32(10, 200, 30, 180));
        allocated.ShouldBeLessThan((width * 4L) + (64L << 20), "the output plus buffers whose size does not grow with the width");
    }

    [Fact]
    public void LargeReduction_StaysAntiAliased_AndMonotonic()
    {
        // 缩小 40 倍：先块平均 5 倍、再 Catmull-Rom 8 倍。棋盘格仍成中灰，渐变仍单调。
        var checkerboard = RasterProcessing.Resize(ProcessingSamples.Checkerboard(800, 80), 20, 2);
        foreach (var p in checkerboard.GetPixelSpan().ToArray())
        {
            p.R.ShouldBeInRange((byte)126, (byte)129);
        }

        var gradient = new RasterImage(4000, 1);
        for (var x = 0; x < 4000; x++)
        {
            gradient[x, 0] = new Rgba32((byte)(x * 255 / 3999), 0, 0);
        }

        var reduced = RasterProcessing.Resize(gradient, 100, 1);
        for (var x = 1; x < 100; x++)
        {
            reduced[x, 0].R.ShouldBeGreaterThanOrEqualTo(reduced[x - 1, 0].R);
        }

        ((double)reduced[50, 0].R).ShouldBe(129, 2);
    }

    [Theory]
    [InlineData(ResamplingFilter.Bicubic, 30, 20)]
    [InlineData(ResamplingFilter.Bicubic, 3, 2)]
    [InlineData(ResamplingFilter.NearestNeighbor, 30, 20)]
    public void Resize_HonoursCancellation(ResamplingFilter filter, int width, int height)
    {
        var source = ProcessingSamples.Pattern(64, 48);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Should.Throw<OperationCanceledException>(() => RasterProcessing.Resize(source, width, height, filter, cancelled.Token));
    }

    [Fact]
    public void SameSize_ReturnsAnExactCopy()
    {
        var source = ProcessingSamples.Pattern(10, 8, alpha: 0);

        var result = RasterProcessing.Resize(source, 10, 8);

        result.ShouldNotBeSameAs(source);
        result.GetPixelSpan().ToArray().ShouldBe(source.GetPixelSpan().ToArray());
    }

    [Theory]
    [InlineData(ResamplingFilter.Bicubic)]
    [InlineData(ResamplingFilter.NearestNeighbor)]
    public void Resize_DoesNotModifyTheInput(ResamplingFilter filter)
    {
        var source = ProcessingSamples.Pattern(17, 11, alpha: 99);
        var before = source.GetPixelSpan().ToArray();

        RasterProcessing.Resize(source, 5, 30, filter);

        source.GetPixelSpan().ToArray().ShouldBe(before);
    }

    [Fact]
    public void Resize_RejectsInvalidArguments()
    {
        var source = new RasterImage(4, 4);

        Should.Throw<ArgumentNullException>(() => RasterProcessing.Resize(null!, 2, 2));
        Should.Throw<ArgumentOutOfRangeException>(() => RasterProcessing.Resize(source, 0, 2));
        Should.Throw<ArgumentOutOfRangeException>(() => RasterProcessing.Resize(source, 2, -1));
        Should.Throw<ArgumentOutOfRangeException>(() => RasterProcessing.Resize(source, 2, 2, (ResamplingFilter)42));
        Should.Throw<ArgumentException>(() => RasterProcessing.Resize(source, 100_000, 100_000));
    }

    [Theory]
    [InlineData("input-48x40.rgba", "exact-catrom-down-20x17.rgba", 20, 17)]
    [InlineData("input-48x40.rgba", "exact-catrom-up-100x90.rgba", 100, 90)]
    [InlineData("input-alpha-48x40.rgba", "exact-alpha-catrom-down-20x17.rgba", 20, 17)]
    [InlineData("input-alpha-48x40.rgba", "exact-alpha-catrom-up-100x90.rgba", 100, 90)]
    public void Bicubic_MatchesTheDoublePrecisionDefinition(string input, string reference, int width, int height)
    {
        var source = ProcessingSamples.FromRgba(ProcessingSamples.ReadAsset(input), ProcessingSamples.FixtureWidth, ProcessingSamples.FixtureHeight);

        var result = RasterProcessing.Resize(source, width, height);

        // 参考值按定义用双精度算出（见 Assets/generate.py），本实现用单精度累加：只允许取整点上差 1。
        RasterAssert.CloseToReference(result, ProcessingSamples.ReadAsset(reference), width, height, maxChannelError: 1, minPsnr: 60);
    }

    [Theory]
    [InlineData("catrom-down-20x17.rgba", 20, 17)]
    [InlineData("catrom-up-100x90.rgba", 100, 90)]
    public void Bicubic_StaysCloseToImageMagickCatrom(string reference, int width, int height)
    {
        var result = RasterProcessing.Resize(ProcessingSamples.FixtureInput(), width, height);

        // ImageMagick 6（Q16、非 HDRI）在两遍之间把中间图夹到值域内，边界上把越界的取样点丢掉再归一化，
        // 而不是延伸边缘像素；硬边与噪声块旁边的过冲因此被它削掉几级到十几级。其余地方一致到一两级。
        RasterAssert.CloseToReference(result, ProcessingSamples.ReadAsset(reference), width, height, maxChannelError: 16, minPsnr: 50);
    }
}
