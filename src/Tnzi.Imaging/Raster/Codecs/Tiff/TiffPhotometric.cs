namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// PhotometricInterpretation 标签（262）的取值里解码器支持的那些。
/// </summary>
internal enum TiffPhotometric
{
    /// <summary>灰度，0 是白色（0，传真件的常见取值）。</summary>
    WhiteIsZero = 0,

    /// <summary>灰度，0 是黑色（1）。</summary>
    BlackIsZero = 1,

    /// <summary>RGB（2）。</summary>
    Rgb = 2,

    /// <summary>调色板（3），颜色来自 ColorMap。</summary>
    Palette = 3,

    /// <summary>分色（5），InkSet = 1 时是 CMYK。</summary>
    Separated = 5
}
