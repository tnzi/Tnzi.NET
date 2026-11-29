namespace Tnzi.Imaging.Raster.Codecs.Jpeg;

/// <summary>
/// 分量所表示的颜色空间。JPEG 本身不规定，由分量数、JFIF / Adobe 标记与分量标识符共同推断。
/// </summary>
internal enum JpegColorSpace
{
    /// <summary>单分量灰度。</summary>
    Grayscale,

    /// <summary>JFIF 的全范围 YCbCr（三分量的默认解释）。</summary>
    YCbCr,

    /// <summary>不做颜色变换的 RGB（Adobe 变换 0，或分量标识符是 'R'、'G'、'B'）。</summary>
    Rgb,

    /// <summary>CMYK（Adobe 变换 0 的四分量）。</summary>
    Cmyk,

    /// <summary>YCCK：前三个分量是 YCbCr 编码的 CMY，第四个是 K（Adobe 变换 2）。</summary>
    Ycck,
}
