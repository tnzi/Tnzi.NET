namespace Tnzi.Imaging.Raster;

/// <summary>
/// 用三次连续的盒式模糊近似高斯模糊：每遍是一个滑动和，每像素每遍 O(1)，开销与 sigma 无关。
/// </summary>
/// <remarks>
/// <para>
/// 精确的离散高斯核宽 2·ceil(3σ) + 1，每像素的乘加次数随 sigma 线性增长；sigma 来自请求时，
/// 这就是一个按请求参数放大的计算量。三次盒式模糊的卷积是分段二次的钟形曲线，与高斯非常接近
/// （中心极限定理：盒子越多越像），而滑动和让每遍的开销与盒宽无关。
/// 盒宽按 Kovesi 的方法取（"Fast Almost-Gaussian Filtering"，2010）：三个奇数宽度 wl 或 wl + 2，
/// 使三个盒子的方差之和 Σ(w² - 1)/12 最接近 σ²。
/// </para>
/// <para>
/// <b>精度</b>：盒宽是整数，三个盒子的有效 σ 比请求值低约 0.17 像素（σ = 3 时低 5.7%，σ = 12 时 1.4%，σ = 64 时 0.3%）。
/// 与同 sigma 的精确高斯核（边缘延伸）相比，8 位输出上逐通道最多差 3～6 级、PSNR 在 43 dB 以上
/// （照片与黑白硬边图，σ = 3～64 实测；测试 <c>GaussianBlurTests</c> 与 ImageMagick 的 -gaussian-blur 比对）。
/// 更小的 sigma 用精确核（<see cref="GaussianAxis"/>），那里核本来就窄。
/// </para>
/// <para>
/// <b>边缘与区域</b>：只在区域内取样、只写区域内的像素。区域两端先各补 Σr 个边缘像素（边缘像素向外延伸），
/// 三遍都在补过边的序列上做，于是结果恰好是「边缘延伸的信号」与三盒复合核的卷积，与精确核的边缘处理一致；
/// 若每一遍各自在区域边缘夹取，第二、三遍延伸的是已经模糊过的边缘值，大 sigma 时边缘会差出十几级。
/// 常数区域仍是同一个常数，区域外的内容不会被糊进来。
/// </para>
/// <para>
/// <b>内存</b>：横向三遍在一行的浮点缓冲里做完，结果写回 8 位图（多一次取整，≤ 0.5 级）；
/// 纵向三遍按列带流式进行（见 <see cref="StreamingBoxFilter"/>），缓冲与列带宽 × 盒宽成正比，
/// 不建与区域同样大的中间图。
/// </para>
/// </remarks>
internal static class BoxBlur
{
    /// <summary>从这个 sigma 起用盒式近似；更小的用精确核（核宽不超过 2·ceil(3·3) + 1 = 19）。</summary>
    public const float MinSigma = 3f;

    /// <summary>盒子的个数。</summary>
    private const int Passes = 3;

    /// <summary>纵向各遍的环形缓冲合计上限（字节），决定列带宽。</summary>
    private const long StripBudgetBytes = 8L * 1024 * 1024;

    /// <summary>一个预乘浮点像素占的字节数（<see cref="Vector4"/>）。</summary>
    private const int BytesPerSample = 16;

    /// <summary>横向每次推入多少个像素（每个缓冲 64 KB）：横向的缓冲与行宽无关。</summary>
    private const int RowSegmentLength = 4096;

    /// <summary>
    /// 就地模糊 <paramref name="image"/> 里的 <paramref name="region"/>（非空、在图内）。
    /// </summary>
    /// <param name="image">要改的图。</param>
    /// <param name="region">区域。</param>
    /// <param name="sigma">标准差，至少 <see cref="MinSigma"/>。</param>
    /// <param name="cancellationToken">每行检查一次。</param>
    public static void Apply(RasterImage image, Rectangle region, float sigma, CancellationToken cancellationToken)
    {
        var radii = BoxRadii(sigma);

        // 只有一列（或一行）时，边缘夹取的盒式滤波在那个方向上是恒等变换，跳过它省掉一次取整。
        if (region.Width > 1)
        {
            BlurRows(image, region, radii, cancellationToken);
        }

        if (region.Height > 1)
        {
            BlurColumns(image, region, radii, cancellationToken);
        }
    }

    /// <summary>
    /// 三个盒子的半径（宽 = 2r + 1）：wl 取不超过理想宽度 sqrt(12σ²/n + 1) 的最大奇数，前 m 个用 wl、其余用 wl + 2，
    /// m 使方差之和最接近 σ²。
    /// </summary>
    internal static int[] BoxRadii(float sigma)
    {
        var variance = (double)sigma * sigma;
        var idealWidth = Math.Sqrt((12d * variance / Passes) + 1d);
        var lower = (int)Math.Floor(idealWidth);
        if (lower % 2 == 0)
        {
            lower--;
        }

        var narrowCount = (int)Math.Round(((12d * variance) - (Passes * lower * lower) - (4d * Passes * lower) - (3d * Passes)) / ((-4d * lower) - 4d));
        narrowCount = Math.Clamp(narrowCount, 0, Passes);

        var radii = new int[Passes];
        for (var i = 0; i < Passes; i++)
        {
            var width = i < narrowCount ? lower : lower + 2;
            radii[i] = (width - 1) / 2;
        }

        return radii;
    }

    /// <summary>
    /// 横向：逐行把「两端各补 Σr 个边缘像素」的预乘序列分段推过三遍流式滤波，最后一遍的输出就地写回。
    /// </summary>
    /// <remarks>
    /// 补边后的序列不落地：第 j 个是行里第 clamp(j - Σr) 个像素的预乘值，推一段算一段。
    /// 就地写回是安全的：最后一遍吐出补边后的第 o 个（行里第 o - Σr 个）时，输入已经推到补边后的第 o + Σr 个，
    /// 即行里第 o 个以后，写回的像素不会再被读到。
    /// </remarks>
    private static void BlurRows(RasterImage image, Rectangle region, int[] radii, CancellationToken cancellationToken)
    {
        var padding = radii.Sum();
        var paddedWidth = checked(region.Width + (2 * padding));
        var stages = new StreamingBoxLine[Passes];
        var buffers = new Vector4[Passes + 1][];
        for (var i = 0; i < Passes; i++)
        {
            stages[i] = new StreamingBoxLine(radii[i], RowSegmentLength);
        }

        for (var i = 0; i <= Passes; i++)
        {
            buffers[i] = new Vector4[RowSegmentLength];
        }

        for (var y = region.Top; y < region.Bottom; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var row = image.GetRowSpan(y).Slice(region.X, region.Width);
            foreach (var stage in stages)
            {
                stage.Reset(paddedWidth);
            }

            var written = 0;
            for (var segmentStart = 0; segmentStart < paddedWidth; segmentStart += RowSegmentLength)
            {
                var segment = buffers[0].AsSpan(0, Math.Min(RowSegmentLength, paddedWidth - segmentStart));
                for (var j = 0; j < segment.Length; j++)
                {
                    segment[j] = PremultipliedColor.Premultiply(row[Math.Clamp(segmentStart + j - padding, 0, row.Length - 1)]);
                }

                written = PushThroughRow(stages, buffers, segment, row, padding, written);
            }
        }
    }

    /// <summary>
    /// 把一段输入推进第一遍，并把沿途能算出的输出一路推到最后一遍；最后一遍的输出写回 <paramref name="row"/>
    /// （补边那几个的输出丢掉）。每一遍推入一段后都先把能取的全部取走，再回到上一遍。
    /// </summary>
    /// <returns>最后一遍到目前为止一共吐出了几个（补边后的下标）。</returns>
    private static int PushThroughRow(StreamingBoxLine[] stages, Vector4[][] buffers, ReadOnlySpan<Vector4> segment, Span<Rgba32> row, int padding, int emitted)
    {
        stages[0].Push(segment);
        int first;
        while ((first = stages[0].Take(buffers[1])) > 0)
        {
            stages[1].Push(buffers[1].AsSpan(0, first));
            int second;
            while ((second = stages[1].Take(buffers[2])) > 0)
            {
                stages[2].Push(buffers[2].AsSpan(0, second));
                int third;
                while ((third = stages[2].Take(buffers[3])) > 0)
                {
                    for (var k = 0; k < third; k++, emitted++)
                    {
                        var x = emitted - padding;
                        if (x >= 0 && x < row.Length)
                        {
                            row[x] = PremultipliedColor.ToPixel(buffers[3][k]);
                        }
                    }
                }
            }
        }

        return emitted;
    }

    /// <summary>
    /// 纵向：按列带把每行推过三遍流式滤波，最后一遍的输出行就地写回。顶上与底下各多推 Σr 遍边缘行，
    /// 与横向的补边一样。
    /// </summary>
    private static void BlurColumns(RasterImage image, Rectangle region, int[] radii, CancellationToken cancellationToken)
    {
        var padding = radii.Sum();
        var paddedHeight = region.Height + (2 * padding);
        long ringRows = 0;
        foreach (var radius in radii)
        {
            ringRows += StreamingBoxFilter.RingRows(paddedHeight, radius);
        }

        var stripWidth = (int)Math.Clamp(StripBudgetBytes / (ringRows * BytesPerSample), 1, region.Width);
        var stages = new StreamingBoxFilter[Passes];
        var buffers = new Vector4[Passes + 1][];
        for (var i = 0; i < Passes; i++)
        {
            stages[i] = new StreamingBoxFilter(paddedHeight, radii[i], stripWidth);
        }

        for (var i = 0; i <= Passes; i++)
        {
            buffers[i] = new Vector4[stripWidth];
        }

        for (var stripStart = 0; stripStart < region.Width; stripStart += stripWidth)
        {
            var columns = new Rectangle(region.X + stripStart, region.Y, Math.Min(stripWidth, region.Width - stripStart), region.Height);
            foreach (var stage in stages)
            {
                stage.Reset(columns.Width);
            }

            for (var y = 0; y < region.Height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var input = buffers[0].AsSpan(0, columns.Width);
                var row = image.GetRowSpan(columns.Y + y).Slice(columns.X, columns.Width);
                for (var x = 0; x < input.Length; x++)
                {
                    input[x] = PremultipliedColor.Premultiply(row[x]);
                }

                // 第一行先多推 Σr 遍（顶边补边），最后一行推完再多推 Σr 遍（底边补边）；buffers[0] 在推的过程中不变。
                var repeats = 1 + (y == 0 ? padding : 0) + (y == region.Height - 1 ? padding : 0);
                for (var i = 0; i < repeats; i++)
                {
                    PushThrough(stages, buffers, image, columns, padding);
                }
            }
        }
    }

    /// <summary>
    /// 把 <c>buffers[0]</c> 里的一行推进第一遍，并把沿途能算出的行一路推到最后一遍；最后一遍的输出写回图里
    /// （补边那几行的输出丢掉）。
    /// </summary>
    /// <remarks>
    /// 就地写回是安全的：最后一遍吐出补边后的第 o 行（图里的第 o - Σr 行）时，输入已经读到补边后的第 o + Σr 行，
    /// 即图里的第 o 行以后，写回的行不会再被读到。
    /// </remarks>
    private static void PushThrough(StreamingBoxFilter[] stages, Vector4[][] buffers, RasterImage image, Rectangle columns, int padding)
    {
        stages[0].Push(buffers[0].AsSpan(0, columns.Width));
        while (stages[0].TryTake(buffers[1], out _))
        {
            stages[1].Push(buffers[1].AsSpan(0, columns.Width));
            while (stages[1].TryTake(buffers[2], out _))
            {
                stages[2].Push(buffers[2].AsSpan(0, columns.Width));
                while (stages[2].TryTake(buffers[3], out var paddedY))
                {
                    WriteRow(image, columns, paddedY - padding, buffers[3]);
                }
            }
        }
    }

    /// <summary>把一行结果写回图里第 <paramref name="y"/> 行（相对列带）；落在补边里的行不写。</summary>
    private static void WriteRow(RasterImage image, Rectangle columns, int y, Vector4[] values)
    {
        if (y < 0 || y >= columns.Height)
        {
            return;
        }

        var target = image.GetRowSpan(columns.Y + y).Slice(columns.X, columns.Width);
        for (var x = 0; x < target.Length; x++)
        {
            target[x] = PremultipliedColor.ToPixel(values[x]);
        }
    }
}
