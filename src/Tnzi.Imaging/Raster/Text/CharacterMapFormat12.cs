namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// cmap 格式 12：覆盖全部 Unicode 平面的分组映射（OpenType 规范「Format 12: Segmented coverage」）。
/// </summary>
/// <remarks>
/// 布局：format、reserved、length（32 位）、language、numGroups，之后是 numGroups 个 12 字节分组
/// （startCharCode、endCharCode、startGlyphID）。分组数是 32 位的：建表时检查它不超过
/// <see cref="FontLimits.MaxCmapGroups"/>、所有分组都放得进 cmap 表；查找时检查分组自身合理
/// （start &lt;= end &lt;= 0x10FFFF）、算出的字形编号不超过 16 位。
/// </remarks>
internal sealed class CharacterMapFormat12 : CharacterMap
{
    private const int NumGroupsOffset = 12;
    private const int GroupsOffset = 16;
    private const int GroupSize = 12;
    private const int MaxCodePoint = 0x10FFFF;
    private const int MaxGlyphId = 0xFFFF;

    private readonly FontTableReader _cmap;
    private readonly long _groups;
    private readonly int _groupCount;

    private CharacterMapFormat12(FontTableReader cmap, long groups, int groupCount)
    {
        _cmap = cmap;
        _groups = groups;
        _groupCount = groupCount;
    }

    /// <summary>
    /// 在 <paramref name="subtableOffset"/> 处建立格式 12 子表。
    /// </summary>
    /// <exception cref="FontFormatException">分组数为 0、超过上限，或分组放不进 cmap 表。</exception>
    public static CharacterMapFormat12 Create(FontTableReader cmap, long subtableOffset)
    {
        var groupCount = cmap.ReadUInt32(subtableOffset + NumGroupsOffset);
        if (groupCount == 0 || groupCount > FontLimits.MaxCmapGroups)
        {
            throw new FontFormatException($"cmap format 12 declares {groupCount} groups; 1 to {FontLimits.MaxCmapGroups} are accepted.");
        }

        var groups = subtableOffset + GroupsOffset;
        if (!cmap.Contains(groups, groupCount * (long)GroupSize))
        {
            throw new FontFormatException($"cmap format 12 declares {groupCount} groups, more than the table holds.");
        }

        return new CharacterMapFormat12(cmap, groups, (int)groupCount);
    }

    /// <inheritdoc />
    public override int GetGlyphIndex(int codePoint)
    {
        if (codePoint is < 0 or > MaxCodePoint)
        {
            return 0;
        }

        // 二分查找第一个 endCharCode >= codePoint 的分组（分组应当升序；乱序只会查错，不会越界）。
        var low = 0;
        var high = _groupCount - 1;
        while (low < high)
        {
            var mid = (low + high) >>> 1;
            if (_cmap.ReadUInt32(_groups + ((long)mid * GroupSize) + 4) < (uint)codePoint)
            {
                low = mid + 1;
            }
            else
            {
                high = mid;
            }
        }

        var at = _groups + ((long)low * GroupSize);
        var start = _cmap.ReadUInt32(at);
        var end = _cmap.ReadUInt32(at + 4);
        if (start > end || end > MaxCodePoint || (uint)codePoint < start || (uint)codePoint > end)
        {
            return 0;
        }

        var glyph = (long)_cmap.ReadUInt32(at + 8) + ((uint)codePoint - start);
        return glyph > MaxGlyphId ? 0 : (int)glyph;
    }
}
