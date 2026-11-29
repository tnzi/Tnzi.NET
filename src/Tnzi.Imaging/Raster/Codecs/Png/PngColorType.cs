namespace Tnzi.Imaging.Raster.Codecs.Png;

/// <summary>
/// IHDR 里的颜色类型（PNG 规范第 11.2.2 节，表 11.1）。
/// </summary>
/// <remarks>数值就是文件里的字节；1、5 与 7 以上不是合法值。</remarks>
internal enum PngColorType : byte
{
    /// <summary>灰度，位深 1、2、4、8、16。</summary>
    Grayscale = 0,

    /// <summary>真彩色 RGB，位深 8、16。</summary>
    Truecolor = 2,

    /// <summary>调色板索引，位深 1、2、4、8。</summary>
    Indexed = 3,

    /// <summary>灰度加 alpha，位深 8、16。</summary>
    GrayscaleAlpha = 4,

    /// <summary>RGBA，位深 8、16。</summary>
    TruecolorAlpha = 6
}
