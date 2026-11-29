namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// VP8L 的四种变换（RFC 9649 第 3.5 节 Table 1，值即码流里的 2 位类型码）。
/// </summary>
internal enum Vp8LTransformType
{
    /// <summary>预测变换。</summary>
    Predictor = 0,

    /// <summary>颜色变换（去相关）。</summary>
    Color = 1,

    /// <summary>减绿变换。</summary>
    SubtractGreen = 2,

    /// <summary>颜色索引（调色板）变换。</summary>
    ColorIndexing = 3,
}
