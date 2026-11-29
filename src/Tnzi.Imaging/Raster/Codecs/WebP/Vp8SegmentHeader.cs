namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 分段（segmentation）参数：最多 4 个段，每段可以有自己的量化索引与环路滤波强度（RFC 6386 第 9.3 节）。
/// </summary>
/// <param name="Enabled">是否启用分段。</param>
/// <param name="UpdateMap">本帧是否给每个宏块编码段号；否则所有宏块都在第 0 段。</param>
/// <param name="AbsoluteValues">段的数值是绝对值（真）还是相对帧级数值的增量（假）。</param>
/// <param name="Quantizers">每段的量化值（7 位有符号）。</param>
/// <param name="FilterLevels">每段的环路滤波强度（6 位有符号）。</param>
/// <param name="TreeProbabilities">段号编码树的 3 个概率。</param>
/// <remarks>
/// 启用了分段却没有更新段数据时，数值保持初值 0、按绝对值解释（libwebp 的行为；关键帧没有前一帧可以继承）。
/// </remarks>
internal sealed record Vp8SegmentHeader(
    bool Enabled,
    bool UpdateMap,
    bool AbsoluteValues,
    int[] Quantizers,
    int[] FilterLevels,
    byte[] TreeProbabilities)
{
    /// <summary>段的个数。</summary>
    public const int SegmentCount = 4;

    /// <summary>段号编码树的概率个数。</summary>
    public const int TreeProbabilityCount = 3;

    /// <summary>段量化值的位数（RFC 6386 第 19.2 节 quantizer_update_value）。</summary>
    private const int QuantizerBits = 7;

    /// <summary>段滤波强度的位数（RFC 6386 第 19.2 节 loop_filter_update_value）。</summary>
    private const int FilterLevelBits = 6;

    /// <summary>段号树概率的位数。</summary>
    private const int ProbabilityBits = 8;

    /// <summary>没有显式给出时的段号树概率。</summary>
    private const byte DefaultTreeProbability = 255;

    /// <summary>从第一分区读出分段参数（RFC 6386 第 19.2 节 update_segmentation）。</summary>
    public static Vp8SegmentHeader Read(Vp8BoolDecoder reader)
    {
        var quantizers = new int[SegmentCount];
        var filterLevels = new int[SegmentCount];
        var probabilities = new byte[TreeProbabilityCount];
        probabilities.AsSpan().Fill(DefaultTreeProbability);

        if (!reader.ReadFlag())
        {
            return new Vp8SegmentHeader(false, false, true, quantizers, filterLevels, probabilities);
        }

        var updateMap = reader.ReadFlag();
        var absolute = true;
        if (reader.ReadFlag())
        {
            absolute = reader.ReadFlag();
            for (var s = 0; s < SegmentCount; s++)
            {
                quantizers[s] = reader.ReadOptionalSigned(QuantizerBits);
            }

            for (var s = 0; s < SegmentCount; s++)
            {
                filterLevels[s] = reader.ReadOptionalSigned(FilterLevelBits);
            }
        }

        if (updateMap)
        {
            for (var i = 0; i < TreeProbabilityCount; i++)
            {
                probabilities[i] = reader.ReadFlag() ? (byte)reader.ReadLiteral(ProbabilityBits) : DefaultTreeProbability;
            }
        }

        return new Vp8SegmentHeader(true, updateMap, absolute, quantizers, filterLevels, probabilities);
    }
}
