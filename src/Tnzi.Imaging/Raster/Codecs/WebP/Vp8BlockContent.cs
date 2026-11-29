namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 一个 4×4 块反量化之后的系数情况，决定重建时做哪种反变换。
/// </summary>
/// <remarks>
/// 三种情况下的结果与对全部 16 个系数做完整反 DCT 逐位相同（全零时完整反变换只加 0，
/// 只有 DC 时每个像素都加 (DC + 4) >> 3），区分它们只是为了省掉多数块上的乘法。
/// </remarks>
internal enum Vp8BlockContent : byte
{
    /// <summary>全部为零：预测值就是结果。</summary>
    None = 0,

    /// <summary>只有 DC 可能非零。</summary>
    DcOnly = 1,

    /// <summary>有 AC 系数。</summary>
    Full = 2,
}
