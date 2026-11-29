namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 环路滤波参数（RFC 6386 第 9.6 节与第 15 节）。
/// </summary>
/// <param name="Simple">用简单滤波器（只滤亮度、每侧只动一个像素）还是普通滤波器。</param>
/// <param name="Level">帧级滤波强度，0-63；为 0 时整帧不滤波（不论各段怎么设）。</param>
/// <param name="Sharpness">锐度，0-7，用来压低内部边缘的阈值。</param>
/// <param name="UseDeltas">是否按参考帧与预测模式调整强度。</param>
/// <param name="ReferenceDeltas">按参考帧的强度增量；关键帧只用第 0 项（帧内）。</param>
/// <param name="ModeDeltas">按预测模式的强度增量；关键帧只用第 0 项（B_PRED 宏块）。</param>
internal sealed record Vp8FilterHeader(bool Simple, int Level, int Sharpness, bool UseDeltas, int[] ReferenceDeltas, int[] ModeDeltas)
{
    /// <summary>参考帧增量与模式增量各自的个数。</summary>
    public const int DeltaCount = 4;

    /// <summary>滤波强度的位数。</summary>
    private const int LevelBits = 6;

    /// <summary>锐度的位数。</summary>
    private const int SharpnessBits = 3;

    /// <summary>增量的位数（RFC 6386 第 19.2 节 delta_magnitude）。</summary>
    private const int DeltaBits = 6;

    /// <summary>从第一分区读出滤波参数（RFC 6386 第 19.2 节 filter_type 至 mb_mode_delta）。</summary>
    public static Vp8FilterHeader Read(Vp8BoolDecoder reader)
    {
        var simple = reader.ReadFlag();
        var level = reader.ReadLiteral(LevelBits);
        var sharpness = reader.ReadLiteral(SharpnessBits);
        var useDeltas = reader.ReadFlag();
        var referenceDeltas = new int[DeltaCount];
        var modeDeltas = new int[DeltaCount];

        if (useDeltas && reader.ReadFlag())
        {
            for (var i = 0; i < DeltaCount; i++)
            {
                referenceDeltas[i] = reader.ReadOptionalSigned(DeltaBits);
            }

            for (var i = 0; i < DeltaCount; i++)
            {
                modeDeltas[i] = reader.ReadOptionalSigned(DeltaBits);
            }
        }

        return new Vp8FilterHeader(simple, level, sharpness, useDeltas, referenceDeltas, modeDeltas);
    }
}
