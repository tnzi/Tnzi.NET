namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 帧级量化索引与五个分量增量（RFC 6386 第 9.6 节 quant_indices）。
/// </summary>
/// <param name="BaseIndex">Y 的 AC 量化索引，0-127，也是各段的基准。</param>
/// <param name="Y1DcDelta">Y 的 DC 增量。</param>
/// <param name="Y2DcDelta">Y2 的 DC 增量。</param>
/// <param name="Y2AcDelta">Y2 的 AC 增量。</param>
/// <param name="UvDcDelta">色度 DC 增量。</param>
/// <param name="UvAcDelta">色度 AC 增量。</param>
internal readonly record struct Vp8QuantIndices(int BaseIndex, int Y1DcDelta, int Y2DcDelta, int Y2AcDelta, int UvDcDelta, int UvAcDelta)
{
    /// <summary>基准索引的位数。</summary>
    private const int IndexBits = 7;

    /// <summary>增量的位数。</summary>
    private const int DeltaBits = 4;

    /// <summary>从第一分区读出量化索引。</summary>
    public static Vp8QuantIndices Read(Vp8BoolDecoder reader)
    {
        var baseIndex = reader.ReadLiteral(IndexBits);
        var y1Dc = reader.ReadOptionalSigned(DeltaBits);
        var y2Dc = reader.ReadOptionalSigned(DeltaBits);
        var y2Ac = reader.ReadOptionalSigned(DeltaBits);
        var uvDc = reader.ReadOptionalSigned(DeltaBits);
        var uvAc = reader.ReadOptionalSigned(DeltaBits);
        return new Vp8QuantIndices(baseIndex, y1Dc, y2Dc, y2Ac, uvDc, uvAc);
    }
}
