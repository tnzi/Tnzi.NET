namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// 第一个额外样本（ExtraSamples 标签，338）的含义。
/// </summary>
internal enum TiffAlphaKind
{
    /// <summary>没有 alpha：没有额外样本，或者额外样本是「未指定」的（被忽略）。</summary>
    None = 0,

    /// <summary>预乘 alpha（ExtraSamples = 1）：颜色样本已经乘过 alpha，输出前要还原。</summary>
    Associated = 1,

    /// <summary>非预乘 alpha（ExtraSamples = 2）：直接就是输出的 alpha。</summary>
    Unassociated = 2
}
