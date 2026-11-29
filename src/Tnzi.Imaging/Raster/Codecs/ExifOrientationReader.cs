namespace Tnzi.Imaging.Raster.Codecs;

/// <summary>
/// 从一段 Exif 数据里读方向标记（TIFF 6.0 第 274 号标签 Orientation，0x0112），供所有携带 Exif 的格式共用。
/// </summary>
/// <remarks>
/// <para>
/// JPEG 的 APP1 段、PNG 的 eXIf 块、WebP 的 EXIF 块装的是同一种东西：一份嵌入的 TIFF 结构，
/// 8 字节的头（字节序 II / MM、魔数 42、第一个 IFD 的偏移），之后是 IFD。JPEG 在它前面加 <c>"Exif\0\0"</c>，
/// PNG 不加，WebP 的写法两种都有，所以前缀可有可无。
/// 方向不落到像素上的格式，会让按浏览器所见画面框选的坐标（例如遮挡编辑）落在另一个位置上。
/// </para>
/// <para>
/// Orientation 按 Exif 2.3 写在 IFD0 里，所以只读 IFD0，不跟随任何子 IFD 或下一个 IFD 的链接：
/// 没有链接可跟，就没有偏移成环、深度失控这类问题。
/// </para>
/// <para>
/// 所有偏移与计数都来自上传者：IFD 的偏移必须落在数据内，条目数按实际放得下的条目截断
/// （声明 65535 个条目的 IFD 只会读到数据结尾为止），每个条目的读取都先确认 12 个字节在数据内。
/// 方向标记读不出来或取值不在 1-8 时一律按 1（不转）：方向是展示上的提示，坏了不值得拒绝整张图。
/// </para>
/// </remarks>
internal static class ExifOrientationReader
{
    /// <summary>JPEG APP1 段里 Exif 数据的前缀 <c>"Exif\0\0"</c>（Exif 2.3 4.5.4）；WebP 的 EXIF 块有时也带。</summary>
    public static ReadOnlySpan<byte> ExifPrefix => "Exif\0\0"u8;

    /// <summary>TIFF 头的长度：字节序 2 + 魔数 2 + IFD0 偏移 4。</summary>
    private const int TiffHeaderLength = 8;

    /// <summary>TIFF 魔数。</summary>
    private const int TiffMagic = 42;

    /// <summary>一个 IFD 条目的长度：标签 2 + 类型 2 + 个数 4 + 值或偏移 4。</summary>
    private const int EntryLength = 12;

    /// <summary>Orientation 标签。</summary>
    private const int OrientationTag = 0x0112;

    /// <summary>TIFF 字段类型 SHORT（16 位无符号）。</summary>
    private const int ShortType = 3;

    /// <summary>
    /// 读方向标记。
    /// </summary>
    /// <param name="exif">TIFF 结构，前面可以带 <see cref="ExifPrefix"/>（JPEG APP1 段的内容、PNG eXIf 块、WebP EXIF 块）。</param>
    /// <returns>1-8；没有方向标记或数据无效时为 1。</returns>
    public static int Read(ReadOnlySpan<byte> exif)
    {
        var tiff = exif.StartsWith(ExifPrefix) ? exif[ExifPrefix.Length..] : exif;
        if (tiff.Length < TiffHeaderLength)
        {
            return OrientationTransform.Normal;
        }

        bool littleEndian;
        if (tiff[0] == (byte)'I' && tiff[1] == (byte)'I')
        {
            littleEndian = true;
        }
        else if (tiff[0] == (byte)'M' && tiff[1] == (byte)'M')
        {
            littleEndian = false;
        }
        else
        {
            return OrientationTransform.Normal;
        }

        if (ReadUInt16(tiff[2..], littleEndian) != TiffMagic)
        {
            return OrientationTransform.Normal;
        }

        // 偏移是 32 位无符号数，按 long 比较，不会因为一个接近 2^32 的值溢出成负数而「通过」检查
        var ifdOffset = (long)ReadUInt32(tiff[4..], littleEndian);
        if (ifdOffset < TiffHeaderLength || ifdOffset > tiff.Length - 2)
        {
            return OrientationTransform.Normal;
        }

        var ifd = tiff[(int)ifdOffset..];
        var declared = ReadUInt16(ifd, littleEndian);
        var available = (ifd.Length - 2) / EntryLength;
        var count = Math.Min(declared, available);

        for (var i = 0; i < count; i++)
        {
            var entry = ifd.Slice(2 + (i * EntryLength), EntryLength);
            if (ReadUInt16(entry, littleEndian) != OrientationTag)
            {
                continue;
            }

            if (ReadUInt16(entry[2..], littleEndian) != ShortType || ReadUInt32(entry[4..], littleEndian) < 1)
            {
                return OrientationTransform.Normal;
            }

            // 一个 SHORT 放在值字段的前两个字节里
            var value = ReadUInt16(entry[8..], littleEndian);
            return value is >= 1 and <= 8 ? value : OrientationTransform.Normal;
        }

        return OrientationTransform.Normal;
    }

    private static int ReadUInt16(ReadOnlySpan<byte> data, bool littleEndian) =>
        littleEndian ? BinaryPrimitives.ReadUInt16LittleEndian(data) : BinaryPrimitives.ReadUInt16BigEndian(data);

    private static uint ReadUInt32(ReadOnlySpan<byte> data, bool littleEndian) =>
        littleEndian ? BinaryPrimitives.ReadUInt32LittleEndian(data) : BinaryPrimitives.ReadUInt32BigEndian(data);
}
