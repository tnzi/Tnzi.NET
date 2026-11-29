namespace Tnzi.Imaging.Raster;

/// <summary>
/// 可分离的二维卷积：先横向、再纵向，在预乘 alpha 的浮点空间里做（见 <see cref="PremultipliedColor"/>），
/// 最后取整、夹到 0..255 写回 8 位像素。
/// </summary>
/// <remarks>
/// <para>
/// <b>内存有界</b>：不建与整幅图同样大的浮点中间图，也不建「输出长度 × 窗口长度」的整张权重表。
/// 纵向卷积每次只需要窗口里的那几行横向结果，这些行放在一个环形缓冲里，每个源行只做一次横向卷积；
/// 纵向权重逐个输出行现算。输出按列切成若干条带：每条带的环形缓冲不超过 <see cref="RingBudgetBytes"/>，
/// 条带内各输出列的横向权重表不超过 <see cref="TableBudgetBytes"/>。横向卷积对每个输出列是独立的，
/// 切带只多出条带边缘那几个源像素的重复预乘。两条轴的窗口长度都有上界（见 <see cref="ConvolutionAxis.MaxTapCount"/>），
/// 所以全部缓冲有与图的宽高无关的上限：环形缓冲与权重表按预算定列带宽，预乘缓冲只装一条列带用到的那段源行，
/// 和图有多宽、多高、缩得多狠都无关。
/// </para>
/// </remarks>
internal static class SeparableConvolution
{
    /// <summary>每条列带的环形缓冲上限（字节）。32 MB：常见尺寸下整幅图只有一条带。</summary>
    private const long RingBudgetBytes = 32L * 1024 * 1024;

    /// <summary>每条列带的横向权重表上限（字节）。</summary>
    private const long TableBudgetBytes = 16L * 1024 * 1024;

    /// <summary>一个预乘浮点像素占的字节数（<see cref="Vector4"/>）。</summary>
    private const int BytesPerSample = 16;

    /// <summary>一个权重占的字节数。</summary>
    private const int BytesPerWeight = 4;

    /// <summary>
    /// 对 <paramref name="source"/> 的 <paramref name="sourceRegion"/> 做可分离卷积，
    /// 结果写进 <paramref name="destination"/> 从 <paramref name="destinationOrigin"/> 开始的同样大小的矩形。
    /// </summary>
    /// <param name="source">源图，只读。</param>
    /// <param name="sourceRegion">取样范围；取样只发生在这个矩形以内（越界的取样点在轴里夹到它的边缘）。</param>
    /// <param name="horizontal">横向轴，源长度等于区域宽度。</param>
    /// <param name="vertical">纵向轴，源长度等于区域高度。</param>
    /// <param name="destination">目标图，可以是另一张图，但不能与源是同一张。</param>
    /// <param name="destinationOrigin">输出矩形的左上角。</param>
    /// <param name="cancellationToken">每个输出行检查一次。</param>
    public static void Apply(RasterImage source, Rectangle sourceRegion, ConvolutionAxis horizontal, ConvolutionAxis vertical, RasterImage destination, Point destinationOrigin, CancellationToken cancellationToken)
    {
        // 内部入口，调用方已校验过区域；这里只守住「轴与区域对得上、输出落在目标图里」，
        // 一旦对不上，后面的切片会越界读写，宁可在这里明确地失败。
        if (horizontal.SourceLength != sourceRegion.Width || vertical.SourceLength != sourceRegion.Height
            || sourceRegion.X < 0 || sourceRegion.Y < 0
            || (long)sourceRegion.X + sourceRegion.Width > source.Width || (long)sourceRegion.Y + sourceRegion.Height > source.Height
            || destinationOrigin.X < 0 || destinationOrigin.Y < 0
            || (long)destinationOrigin.X + horizontal.OutputLength > destination.Width
            || (long)destinationOrigin.Y + vertical.OutputLength > destination.Height
            || ReferenceEquals(source, destination))
        {
            throw new ArgumentException("The convolution axes do not match the source region or the destination.");
        }

        var outputWidth = horizontal.OutputLength;
        var ringRows = vertical.MaxTapCount;
        var stripWidth = (int)Math.Clamp(
            Math.Min(RingBudgetBytes / ((long)ringRows * BytesPerSample), TableBudgetBytes / ((long)horizontal.MaxTapCount * BytesPerWeight)),
            1,
            outputWidth);

        var ring = new Vector4[ringRows * stripWidth];
        var ringTags = new int[ringRows];
        var accumulator = new Vector4[stripWidth];
        var premultiplied = new Vector4[MaxStripSourceLength(horizontal, stripWidth)];
        var verticalWeights = new float[ringRows];
        var table = new ConvolutionStripTable(stripWidth, horizontal.MaxTapCount);

        for (var stripStart = 0; stripStart < outputWidth; stripStart += stripWidth)
        {
            var width = Math.Min(stripWidth, outputWidth - stripStart);
            table.Load(horizontal, stripStart, width);
            ringTags.AsSpan().Fill(-1);

            for (var outputY = 0; outputY < vertical.OutputLength; outputY++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var (firstRow, rowCount) = vertical.Window(outputY);
                var weights = verticalWeights.AsSpan(0, rowCount);
                vertical.GetWeights(outputY, weights);

                var sum = accumulator.AsSpan(0, width);
                sum.Clear();

                for (var k = 0; k < weights.Length; k++)
                {
                    var row = firstRow + k;
                    var slot = row % ringRows;
                    var filtered = ring.AsSpan(slot * stripWidth, width);

                    if (ringTags[slot] != row)
                    {
                        var sourceRow = source.GetRowSpan(sourceRegion.Y + row).Slice(sourceRegion.X + table.SourceStart, table.SourceEnd - table.SourceStart);
                        FilterRow(sourceRow, table, premultiplied, filtered);
                        ringTags[slot] = row;
                    }

                    var weight = weights[k];
                    if (weight == 0f)
                    {
                        continue;
                    }

                    for (var x = 0; x < sum.Length; x++)
                    {
                        sum[x] += filtered[x] * weight;
                    }
                }

                var target = destination.GetRowSpan(destinationOrigin.Y + outputY).Slice(destinationOrigin.X + stripStart, width);
                for (var x = 0; x < target.Length; x++)
                {
                    target[x] = PremultipliedColor.ToPixel(sum[x]);
                }
            }
        }
    }

    /// <summary>
    /// 各条列带横向取样用到的源列数的最大值，即预乘缓冲要多长。
    /// </summary>
    /// <remarks>
    /// 预乘缓冲只装一条列带用到的那一段源行，不装整个源行：一张 4000 万 × 1 的图，整行预乘就是 640 MB，
    /// 而同样像素数的方图一行只有一百 KB，内存随宽高比而不是像素数增长。一条列带用到的源列数
    /// 约为「列带宽 × 缩小倍数 + 窗口长度」，列带宽已经按预算夹过，所以这个长度同样有界。
    /// 这里只调 <see cref="ConvolutionAxis.Window"/>（不算权重），开销是每个输出列一次。
    /// </remarks>
    private static int MaxStripSourceLength(ConvolutionAxis horizontal, int stripWidth)
    {
        var longest = 0;
        for (var stripStart = 0; stripStart < horizontal.OutputLength; stripStart += stripWidth)
        {
            var end = (int)Math.Min((long)stripStart + stripWidth, horizontal.OutputLength);
            var sourceStart = int.MaxValue;
            var sourceEnd = 0;
            for (var i = stripStart; i < end; i++)
            {
                var (start, count) = horizontal.Window(i);
                sourceStart = Math.Min(sourceStart, start);
                sourceEnd = Math.Max(sourceEnd, start + count);
            }

            longest = Math.Max(longest, sourceEnd - sourceStart);
        }

        return longest;
    }

    /// <summary>
    /// 横向卷积一个源行：<paramref name="sourceRow"/> 是这条列带用到的那一段（从源列 <see cref="ConvolutionStripTable.SourceStart"/> 起），
    /// 先预乘，再为列带里的每个输出列求加权和。
    /// </summary>
    private static void FilterRow(ReadOnlySpan<Rgba32> sourceRow, ConvolutionStripTable table, Vector4[] premultipliedBuffer, Span<Vector4> filtered)
    {
        var premultiplied = premultipliedBuffer.AsSpan(0, sourceRow.Length);
        for (var x = 0; x < sourceRow.Length; x++)
        {
            premultiplied[x] = PremultipliedColor.Premultiply(sourceRow[x]);
        }

        for (var i = 0; i < filtered.Length; i++)
        {
            var weights = table.ColumnWeights(i);
            var window = premultiplied.Slice(table.ColumnStart(i), weights.Length);

            var value = Vector4.Zero;
            for (var k = 0; k < weights.Length; k++)
            {
                value += window[k] * weights[k];
            }

            filtered[i] = value;
        }
    }
}
