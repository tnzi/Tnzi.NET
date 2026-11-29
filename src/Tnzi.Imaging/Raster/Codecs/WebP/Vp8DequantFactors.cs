namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 一个段的反量化步长：Y、Y2、色度各自的 DC 与 AC（RFC 6386 第 14.1 节）。
/// </summary>
internal readonly record struct Vp8DequantFactors(int Y1Dc, int Y1Ac, int Y2Dc, int Y2Ac, int UvDc, int UvAc)
{
    /// <summary>量化索引的上限（RFC 6386 第 14.1 节，表长 128）。</summary>
    private const int MaxIndex = Vp8Tables.QuantizerIndexCount - 1;

    /// <summary>色度 DC 索引的上限：规范把色度 DC 步长封顶在 132（表中第 117 项）。</summary>
    private const int MaxUvDcIndex = 117;

    /// <summary>Y2 的 AC 步长是表值乘以 155/100（RFC 6386 第 14.1 节）。</summary>
    private const int Y2AcNumerator = 155;

    /// <summary>Y2 AC 缩放的分母。</summary>
    private const int Y2AcDenominator = 100;

    /// <summary>Y2 的 AC 步长下限。</summary>
    private const int MinY2Ac = 8;

    /// <summary>Y2 的 DC 步长是表值的 2 倍。</summary>
    private const int Y2DcScale = 2;

    /// <summary>
    /// 算出 4 个段各自的步长；未启用分段时 4 项相同。
    /// </summary>
    /// <remarks>
    /// 段量化值（或「基准 + 段增量」）先不裁剪，加上各分量的增量之后再裁到表的范围，与 libwebp 一致：
    /// 任何声明的值都只会落在表内，不存在越界的表下标。
    /// </remarks>
    public static Vp8DequantFactors[] ForSegments(Vp8SegmentHeader segmentation, Vp8QuantIndices indices)
    {
        var result = new Vp8DequantFactors[Vp8SegmentHeader.SegmentCount];
        for (var s = 0; s < result.Length; s++)
        {
            var q = indices.BaseIndex;
            if (segmentation.Enabled)
            {
                q = segmentation.AbsoluteValues ? segmentation.Quantizers[s] : q + segmentation.Quantizers[s];
            }

            var dc = Vp8Tables.DcQuantizerSteps;
            var ac = Vp8Tables.AcQuantizerSteps;
            var y2Ac = ac[Clamp(q + indices.Y2AcDelta, MaxIndex)] * Y2AcNumerator / Y2AcDenominator;

            result[s] = new Vp8DequantFactors(
                Y1Dc: dc[Clamp(q + indices.Y1DcDelta, MaxIndex)],
                Y1Ac: ac[Clamp(q, MaxIndex)],
                Y2Dc: dc[Clamp(q + indices.Y2DcDelta, MaxIndex)] * Y2DcScale,
                Y2Ac: Math.Max(y2Ac, MinY2Ac),
                UvDc: dc[Clamp(q + indices.UvDcDelta, MaxUvDcIndex)],
                UvAc: ac[Clamp(q + indices.UvAcDelta, MaxIndex)]);
        }

        return result;
    }

    private static int Clamp(int index, int max) => Math.Clamp(index, 0, max);
}
