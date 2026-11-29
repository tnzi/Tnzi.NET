namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// 解码器会读的 TIFF 标签号（TIFF 6.0 第 8 节「Baseline Fields」与第 11、14、21 节的扩展）。
/// </summary>
/// <remarks>
/// 不在这里的标签一律忽略，也不校验它们的取值位置：解码器从不读它们，越界的偏移对它们无害。
/// </remarks>
internal static class TiffTag
{
    /// <summary>ImageWidth（256）：每行像素数。</summary>
    public const ushort ImageWidth = 256;

    /// <summary>ImageLength（257）：行数。</summary>
    public const ushort ImageLength = 257;

    /// <summary>BitsPerSample（258）：每个样本的位数，每个样本一个值。</summary>
    public const ushort BitsPerSample = 258;

    /// <summary>Compression（259）。</summary>
    public const ushort Compression = 259;

    /// <summary>PhotometricInterpretation（262）。</summary>
    public const ushort Photometric = 262;

    /// <summary>FillOrder（266）：1 = 字节内高位在前，2 = 低位在前。</summary>
    public const ushort FillOrder = 266;

    /// <summary>StripOffsets（273）。</summary>
    public const ushort StripOffsets = 273;

    /// <summary>Orientation（274）。</summary>
    public const ushort Orientation = 274;

    /// <summary>SamplesPerPixel（277）。</summary>
    public const ushort SamplesPerPixel = 277;

    /// <summary>RowsPerStrip（278）。</summary>
    public const ushort RowsPerStrip = 278;

    /// <summary>StripByteCounts（279）。</summary>
    public const ushort StripByteCounts = 279;

    /// <summary>PlanarConfiguration（284）：1 = 样本交错，2 = 每个样本一个平面。</summary>
    public const ushort PlanarConfiguration = 284;

    /// <summary>T4Options（292，第 11 节）：位 0 = 二维编码，位 1 = 非压缩模式，位 2 = EOL 前有填充位。</summary>
    public const ushort T4Options = 292;

    /// <summary>T6Options（293，第 11 节）：位 1 = 允许非压缩模式。</summary>
    public const ushort T6Options = 293;

    /// <summary>Predictor（317，第 14 节）。</summary>
    public const ushort Predictor = 317;

    /// <summary>ColorMap（320）：调色板，3 × 2^BitsPerSample 个 16 位值，先全部红色，再绿色，再蓝色。</summary>
    public const ushort ColorMap = 320;

    /// <summary>TileWidth（322，第 15 节）。</summary>
    public const ushort TileWidth = 322;

    /// <summary>TileLength（323）。</summary>
    public const ushort TileLength = 323;

    /// <summary>TileOffsets（324）。</summary>
    public const ushort TileOffsets = 324;

    /// <summary>TileByteCounts（325）。</summary>
    public const ushort TileByteCounts = 325;

    /// <summary>InkSet（332，第 16 节）：1 = CMYK。</summary>
    public const ushort InkSet = 332;

    /// <summary>ExtraSamples（338）：0 = 未指定，1 = 预乘 alpha，2 = 非预乘 alpha。</summary>
    public const ushort ExtraSamples = 338;

    /// <summary>SampleFormat（339，第 19 节）：1 = 无符号整数，2 = 有符号整数，3 = 浮点，4 = 未定义。</summary>
    public const ushort SampleFormat = 339;

    /// <summary>
    /// 解码器读取的全部标签；IFD 里其它标签直接跳过。
    /// </summary>
    public static bool IsKnown(ushort tag) => tag switch
    {
        ImageWidth or ImageLength or BitsPerSample or Compression or Photometric or FillOrder
            or StripOffsets or Orientation or SamplesPerPixel or RowsPerStrip or StripByteCounts
            or PlanarConfiguration or T4Options or T6Options or Predictor or ColorMap
            or TileWidth or TileLength or TileOffsets or TileByteCounts
            or InkSet or ExtraSamples or SampleFormat => true,
        _ => false
    };
}
