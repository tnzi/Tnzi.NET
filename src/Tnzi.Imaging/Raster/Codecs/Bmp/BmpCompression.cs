namespace Tnzi.Imaging.Raster.Codecs.Bmp;

/// <summary>
/// BITMAPINFOHEADER 的 biCompression 字段（Windows GDI 的 BI_* 常量）。
/// </summary>
internal enum BmpCompression : uint
{
    /// <summary>BI_RGB：不压缩；16 / 32 位用默认掩码。</summary>
    Rgb = 0,

    /// <summary>BI_RLE8：8 位索引的游程编码。</summary>
    Rle8 = 1,

    /// <summary>BI_RLE4：4 位索引的游程编码。</summary>
    Rle4 = 2,

    /// <summary>BI_BITFIELDS：不压缩，16 / 32 位像素按 R、G、B（V3 起含 A）掩码取通道。</summary>
    BitFields = 3,

    /// <summary>BI_JPEG：像素数据是一个 JPEG 文件（打印机用），不支持。</summary>
    Jpeg = 4,

    /// <summary>BI_PNG：像素数据是一个 PNG 文件（打印机用），不支持。</summary>
    Png = 5,

    /// <summary>BI_ALPHABITFIELDS：同 BI_BITFIELDS，但 40 字节的头后面跟四个掩码（含 alpha）。</summary>
    AlphaBitFields = 6
}
