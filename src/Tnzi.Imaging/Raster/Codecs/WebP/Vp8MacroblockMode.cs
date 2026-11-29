namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 16×16 亮度块与 8×8 色度块共用的帧内预测模式（RFC 6386 第 11.2 节 intra_mbmode 的前四个）。
/// </summary>
/// <remarks>
/// 第五种 B_PRED（亮度按 16 个 4×4 子块各自预测）不在这里：它由宏块头里单独的一位区分，
/// 见 <see cref="Vp8MacroblockHeader.IsSubblockPredicted"/>。
/// </remarks>
internal enum Vp8MacroblockMode : byte
{
    /// <summary>上方与左侧像素的均值；在帧的上边或左边缺一侧时只用另一侧，两侧都缺时取 128。</summary>
    DC = 0,

    /// <summary>逐列复制上方一行（V_PRED）。</summary>
    Vertical = 1,

    /// <summary>逐行复制左侧一列（H_PRED）。</summary>
    Horizontal = 2,

    /// <summary>TrueMotion：左 + 上 - 左上（TM_PRED）。</summary>
    TrueMotion = 3,
}
