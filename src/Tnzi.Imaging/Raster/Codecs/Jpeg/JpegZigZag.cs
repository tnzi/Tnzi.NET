namespace Tnzi.Imaging.Raster.Codecs.Jpeg;

/// <summary>
/// 之字形扫描顺序（ITU-T T.81 图 A.6）：码流里第 k 个系数在 8×8 块里的自然（行优先）位置。
/// </summary>
/// <remarks>
/// 量化表在 DQT 段里、AC 系数在熵编码数据里都按之字形顺序排列；本解码器与编码器在内存里一律用自然顺序，
/// 只在读写码流时经这张表换算一次。
/// </remarks>
internal static class JpegZigZag
{
    /// <summary>一个块的系数个数。</summary>
    public const int BlockSize = 64;

    /// <summary>最后一个系数在之字形序列里的下标。</summary>
    public const int LastIndex = BlockSize - 1;

    /// <summary>之字形下标 → 自然顺序下标。</summary>
    public static ReadOnlySpan<byte> ToNatural =>
    [
        0, 1, 8, 16, 9, 2, 3, 10,
        17, 24, 32, 25, 18, 11, 4, 5,
        12, 19, 26, 33, 40, 48, 41, 34,
        27, 20, 13, 6, 7, 14, 21, 28,
        35, 42, 49, 56, 57, 50, 43, 36,
        29, 22, 15, 23, 30, 37, 44, 51,
        58, 59, 52, 45, 38, 31, 39, 46,
        53, 60, 61, 54, 47, 55, 62, 63,
    ];
}
