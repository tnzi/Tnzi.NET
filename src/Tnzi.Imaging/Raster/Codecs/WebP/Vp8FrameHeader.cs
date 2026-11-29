namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 关键帧的压缩帧头：第一分区开头、宏块数据之前的全部字段（RFC 6386 第 9.2-9.11 节与第 19.2 节）。
/// </summary>
/// <param name="ColorSpace">色彩空间位。规范只定义了 0（YUV），1 是保留值；解码方式不变，与 libwebp 一样只读不用。</param>
/// <param name="ClampingType">裁剪类型位。1 表示编码器保证无需裁剪；本解码器始终裁剪，结果相同。</param>
/// <param name="Segmentation">分段参数。</param>
/// <param name="Filter">环路滤波参数。</param>
/// <param name="PartitionCount">DCT 系数分区数：1、2、4 或 8。</param>
/// <param name="Quantizers">量化索引。</param>
/// <param name="CoefficientProbabilities">应用了本帧更新之后的系数概率，长度 <see cref="Vp8Tables.CoefficientProbabilityLength"/>。</param>
/// <param name="SkipProbability">「宏块没有非零系数」标志的概率；为 null 表示帧里不编码这个标志（每个宏块都带系数数据）。</param>
internal sealed record Vp8FrameHeader(
    int ColorSpace,
    int ClampingType,
    Vp8SegmentHeader Segmentation,
    Vp8FilterHeader Filter,
    int PartitionCount,
    Vp8QuantIndices Quantizers,
    byte[] CoefficientProbabilities,
    int? SkipProbability)
{
    /// <summary>分区数以 2 的幂次编码，占 2 位。</summary>
    private const int PartitionCountBits = 2;

    /// <summary>概率字段的位数。</summary>
    private const int ProbabilityBits = 8;

    /// <summary>
    /// 从第一分区读出帧头。读完后调用方要检查 <see cref="Vp8BoolDecoder.IsPastEnd"/>：
    /// 越过末尾说明第一分区在帧头里就截断了。
    /// </summary>
    public static Vp8FrameHeader Read(Vp8BoolDecoder reader)
    {
        var colorSpace = reader.ReadFlag() ? 1 : 0;
        var clampingType = reader.ReadFlag() ? 1 : 0;
        var segmentation = Vp8SegmentHeader.Read(reader);
        var filter = Vp8FilterHeader.Read(reader);
        var partitionCount = 1 << reader.ReadLiteral(PartitionCountBits);
        var quantizers = Vp8QuantIndices.Read(reader);

        // refresh_entropy_probs：只对后续帧有意义，WebP 只有这一帧
        reader.ReadFlag();

        var probabilities = ReadCoefficientProbabilities(reader);
        int? skipProbability = reader.ReadFlag() ? reader.ReadLiteral(ProbabilityBits) : null;

        return new Vp8FrameHeader(colorSpace, clampingType, segmentation, filter, partitionCount, quantizers, probabilities, skipProbability);
    }

    /// <summary>
    /// 从默认系数概率出发，按更新概率逐项决定是否换成帧头里给出的新值（RFC 6386 第 13.4 节）。
    /// </summary>
    private static byte[] ReadCoefficientProbabilities(Vp8BoolDecoder reader)
    {
        var probabilities = Vp8Tables.DefaultCoefficientProbabilities.ToArray();
        var updates = Vp8Tables.CoefficientUpdateProbabilities;
        for (var i = 0; i < probabilities.Length; i++)
        {
            if (reader.ReadBit(updates[i]))
            {
                probabilities[i] = (byte)reader.ReadLiteral(ProbabilityBits);
            }
        }

        return probabilities;
    }
}
