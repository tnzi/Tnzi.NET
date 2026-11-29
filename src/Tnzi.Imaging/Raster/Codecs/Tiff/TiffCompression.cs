namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// Compression 标签（259）的取值里解码器认得的那些。
/// </summary>
internal enum TiffCompression
{
    /// <summary>不压缩（1）。</summary>
    None = 1,

    /// <summary>CCITT 改进霍夫曼游程编码（2，TIFF 6.0 第 10 节）：一维编码，没有 EOL，每行从字节边界开始。</summary>
    CcittRle = 2,

    /// <summary>CCITT T.4（3，Group 3 传真，TIFF 6.0 第 11 节）：每行以 EOL 开头，一维或二维编码。</summary>
    CcittT4 = 3,

    /// <summary>CCITT T.6（4，Group 4 传真）：全部二维编码，没有 EOL。</summary>
    CcittT6 = 4,

    /// <summary>LZW（5，TIFF 6.0 第 13 节）。</summary>
    Lzw = 5,

    /// <summary>旧式 JPEG（6，TIFF 6.0 第 22 节，已废弃）。</summary>
    OldJpeg = 6,

    /// <summary>JPEG（7，TIFF Technical Note 2）。</summary>
    Jpeg = 7,

    /// <summary>Deflate（8，Adobe 登记的 zlib 流）。</summary>
    Deflate = 8,

    /// <summary>PackBits（32773，TIFF 6.0 第 9 节）。</summary>
    PackBits = 32773,

    /// <summary>Deflate 的旧编号（32946，早期 libtiff 写的同一种 zlib 流）。</summary>
    DeflateLegacy = 32946
}
