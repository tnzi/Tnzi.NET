namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// 读字体文件头：单个字体只有一个字面（偏移 0）；TrueType 集合（.ttc）列出各字面表目录的偏移。
/// </summary>
/// <remarks>
/// 依据 OpenType 规范「Font Collections」：TTC 头 = 'ttcf'、主版本号（1 或 2）、次版本号、字面数 numFonts、
/// numFonts 个 32 位偏移；版本 2 在其后还有数字签名字段，这里用不到。
/// </remarks>
internal static class SfntHeader
{
    /// <summary>单个字体的表目录头：sfntVersion、numTables、searchRange、entrySelector、rangeShift。</summary>
    public const int OffsetTableSize = 12;

    /// <summary>TTC 头里字面偏移数组之前的部分：标签、版本、numFonts。</summary>
    private const int CollectionHeaderSize = 12;

    /// <summary>
    /// 列出文件里每个字面的表目录偏移。
    /// </summary>
    /// <exception cref="FontFormatException">太短、集合头损坏、字面数为 0 或超过 <see cref="FontLimits.MaxFacesPerCollection"/>。</exception>
    public static long[] ReadFaceOffsets(FontSourceReader reader)
    {
        if (reader.Length < OffsetTableSize)
        {
            throw new FontFormatException($"The data is {reader.Length} bytes, too short to be a font.");
        }

        var header = reader.Read(0, CollectionHeaderSize);
        var tag = BinaryPrimitives.ReadUInt32BigEndian(header);
        if (tag != TableTags.Collection)
        {
            return [0];
        }

        var majorVersion = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(4));
        if (majorVersion is not (1 or 2))
        {
            throw new FontFormatException($"Unsupported TrueType collection version {majorVersion}.");
        }

        // 字面数是 32 位的：先与上限比较，再按它读偏移数组。声明一百万个字面的 12 字节文件在这里就结束了。
        var faceCount = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(8));
        if (faceCount == 0 || faceCount > FontLimits.MaxFacesPerCollection)
        {
            throw new FontFormatException($"The TrueType collection declares {faceCount} faces; 1 to {FontLimits.MaxFacesPerCollection} are accepted.");
        }

        var offsets = reader.Read(CollectionHeaderSize, (int)faceCount * 4);
        var result = new long[faceCount];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = BinaryPrimitives.ReadUInt32BigEndian(offsets.AsSpan(i * 4));
        }

        return result;
    }
}
