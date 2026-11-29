namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// cmap 表选出的一张 Unicode 子表：把码位映射到字形编号，映射不到为 0（.notdef）。
/// </summary>
/// <remarks>
/// <para>
/// 只支持格式 4（BMP 分段映射）与格式 12（分段覆盖全部平面）。子表按 (3,10)、(0,4)、(0,3)、(3,1) 的顺序挑选，
/// 这几种都是 Unicode；之后再试其余平台 0 的子表。一张子表结构不对就试下一张，全都不行才拒绝字体。
/// </para>
/// <para>
/// 查找时读到的每个数组元素都在 cmap 表之内检查：分段数组或 glyphIdArray 指向表外时，
/// 那个码位按「没有字形」处理，而不是读到别的表里去。
/// </para>
/// </remarks>
internal abstract class CharacterMap
{
    private const int HeaderSize = 4;
    private const int EncodingRecordSize = 8;

    private const ushort PlatformUnicode = 0;
    private const ushort PlatformWindows = 3;

    /// <summary>子表的优先顺序：(平台, 编码)。</summary>
    private static readonly (ushort Platform, ushort Encoding)[] Preference =
    [
        (PlatformWindows, 10),
        (PlatformUnicode, 4),
        (PlatformUnicode, 3),
        (PlatformWindows, 1),
        (PlatformUnicode, 6),
        (PlatformUnicode, 2),
        (PlatformUnicode, 1),
        (PlatformUnicode, 0)
    ];

    /// <summary>
    /// 一个码位对应的字形编号；没有映射时为 0。
    /// </summary>
    /// <param name="codePoint">Unicode 码位，0-0x10FFFF。</param>
    public abstract int GetGlyphIndex(int codePoint);

    /// <summary>
    /// 从 cmap 表里挑一张能用的 Unicode 子表。
    /// </summary>
    /// <exception cref="FontFormatException">没有格式 4 或 12 的 Unicode 子表，或它们全都损坏。</exception>
    public static CharacterMap Read(FontTableReader cmap)
    {
        var recordCount = cmap.ReadUInt16(2);
        var available = (cmap.Length - HeaderSize) / EncodingRecordSize;
        recordCount = (ushort)Math.Min(recordCount, available);

        FontFormatException? lastError = null;
        foreach (var (platform, encoding) in Preference)
        {
            for (var i = 0; i < recordCount; i++)
            {
                var at = HeaderSize + ((long)i * EncodingRecordSize);
                if (cmap.ReadUInt16(at) != platform || cmap.ReadUInt16(at + 2) != encoding)
                {
                    continue;
                }

                try
                {
                    var subtable = TryCreate(cmap, cmap.ReadUInt32(at + 4));
                    if (subtable is not null)
                    {
                        return subtable;
                    }
                }
                catch (FontFormatException ex)
                {
                    // 这张子表坏了：记下来，接着试下一张。
                    lastError = ex;
                }
            }
        }

        throw lastError is null
            ? new FontFormatException("The font has no Unicode character map in format 4 or 12.")
            : new FontFormatException($"The font's Unicode character maps are all damaged: {lastError.Message}", lastError);
    }

    private static CharacterMap? TryCreate(FontTableReader cmap, long subtableOffset)
    {
        var format = cmap.ReadUInt16(subtableOffset);
        return format switch
        {
            4 => CharacterMapFormat4.Create(cmap, subtableOffset),
            12 => CharacterMapFormat12.Create(cmap, subtableOffset),
            _ => null
        };
    }
}
