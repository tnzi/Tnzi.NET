namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// cmap 格式 4：BMP 码位的分段映射（OpenType 规范「Format 4: Segment mapping to delta values」）。
/// </summary>
/// <remarks>
/// <para>
/// 布局：format、length、language、segCountX2、searchRange、entrySelector、rangeShift，之后是四个各 segCount 项的
/// uint16 数组 endCode、（2 字节保留）startCode、idDelta、idRangeOffset，最后是 glyphIdArray。
/// </para>
/// <para>
/// 子表自己的 length 字段只有 16 位，大字体里常常是错的（超过 64 KB 时被截断或回绕），所以边界一律按整张 cmap 表算，
/// 不信它。四个分段数组必须整个放得下（建表时检查）；idRangeOffset 算出的 glyphIdArray 地址逐次检查，
/// 落在表外就当作没有映射。这挡住的是「一个分段的 idRangeOffset 把读取引到表外」。
/// </para>
/// </remarks>
internal sealed class CharacterMapFormat4 : CharacterMap
{
    private const int SegCountX2Offset = 6;
    private const int EndCodeOffset = 14;

    /// <summary>endCode 数组与 startCode 数组之间的 reservedPad。</summary>
    private const int ReservedPadSize = 2;

    private const int MaxBmpCodePoint = 0xFFFF;

    private readonly FontTableReader _cmap;
    private readonly long _endCodes;
    private readonly long _startCodes;
    private readonly long _idDeltas;
    private readonly long _idRangeOffsets;
    private readonly int _segmentCount;

    private CharacterMapFormat4(FontTableReader cmap, long subtableOffset, int segmentCount)
    {
        _cmap = cmap;
        _segmentCount = segmentCount;
        var arrayBytes = 2L * segmentCount;
        _endCodes = subtableOffset + EndCodeOffset;
        _startCodes = _endCodes + arrayBytes + ReservedPadSize;
        _idDeltas = _startCodes + arrayBytes;
        _idRangeOffsets = _idDeltas + arrayBytes;
    }

    /// <summary>
    /// 在 <paramref name="subtableOffset"/> 处建立格式 4 子表。
    /// </summary>
    /// <exception cref="FontFormatException">segCountX2 为 0 或奇数，或四个分段数组放不进 cmap 表。</exception>
    public static CharacterMapFormat4 Create(FontTableReader cmap, long subtableOffset)
    {
        var segCountX2 = cmap.ReadUInt16(subtableOffset + SegCountX2Offset);
        if (segCountX2 == 0 || (segCountX2 & 1) != 0)
        {
            throw new FontFormatException($"cmap format 4 has an invalid segCountX2 of {segCountX2}.");
        }

        var segmentCount = segCountX2 / 2;
        var arraysEnd = subtableOffset + EndCodeOffset + ReservedPadSize + (4L * segCountX2);
        if (!cmap.Contains(subtableOffset, arraysEnd - subtableOffset))
        {
            throw new FontFormatException($"cmap format 4 declares {segmentCount} segments, more than the table holds.");
        }

        return new CharacterMapFormat4(cmap, subtableOffset, segmentCount);
    }

    /// <inheritdoc />
    public override int GetGlyphIndex(int codePoint)
    {
        if (codePoint is < 0 or > MaxBmpCodePoint)
        {
            return 0;
        }

        // 二分查找第一个 endCode >= codePoint 的分段。分段应当按 endCode 升序排列；
        // 不是升序的恶意表只会让查找结果不对，每次读取仍在边界之内，循环次数仍是 log2(segCount)。
        var low = 0;
        var high = _segmentCount - 1;
        while (low < high)
        {
            var mid = (low + high) >>> 1;
            if (_cmap.ReadUInt16(_endCodes + (2L * mid)) < codePoint)
            {
                low = mid + 1;
            }
            else
            {
                high = mid;
            }
        }

        var segment = low;
        var endCode = _cmap.ReadUInt16(_endCodes + (2L * segment));
        var startCode = _cmap.ReadUInt16(_startCodes + (2L * segment));
        if (codePoint > endCode || codePoint < startCode)
        {
            return 0;
        }

        var idDelta = _cmap.ReadUInt16(_idDeltas + (2L * segment));
        var idRangeOffsetAt = _idRangeOffsets + (2L * segment);
        var idRangeOffset = _cmap.ReadUInt16(idRangeOffsetAt);
        if (idRangeOffset == 0)
        {
            return (codePoint + idDelta) & 0xFFFF;
        }

        // 规范的「指针技巧」：glyphIdArray 元素地址 = idRangeOffset 字段自身的地址 + idRangeOffset + 2 × (c - startCode)。
        var glyphAt = idRangeOffsetAt + idRangeOffset + (2L * (codePoint - startCode));
        if (!_cmap.Contains(glyphAt, 2))
        {
            return 0;
        }

        var glyph = _cmap.ReadUInt16(glyphAt);
        return glyph == 0 ? 0 : (glyph + idDelta) & 0xFFFF;
    }
}
