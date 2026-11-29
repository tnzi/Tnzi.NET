namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// loca 表：每个字形在 glyf 表里的起止偏移（OpenType 规范「loca - Index to Location」）。
/// </summary>
/// <remarks>
/// <para>
/// 短格式（indexToLocFormat 0）存的是偏移除以 2 的 uint16，长格式（1）存 uint32；共 numGlyphs + 1 项，
/// 字形 i 的数据是 [loca[i], loca[i+1])。
/// </para>
/// <para>
/// 建表时把全部偏移验证一遍：单调不减、最后一项不超过 glyf 表长度。之后每个字形的区间都必然落在 glyf 之内，
/// 读字形时不会被一个指向表外（或起点大于终点）的偏移引出 glyf。这一遍是 O(字形数) 的整数比较，
/// 中日韩字体的六万多个字形也只要零点几毫秒。
/// </para>
/// <para>
/// loca 比 numGlyphs 要求的短时不拒绝字体，而是把可用字形数收窄到 loca 真正描述的那些：
/// 更多的字形编号一律当作不存在。这挡住「声明 65535 个字形、表却只有几个字节」的文件
/// 让任何按字形数做的事情读到表外。
/// </para>
/// </remarks>
internal sealed class GlyphLocations
{
    private readonly FontTableReader _loca;
    private readonly bool _longFormat;

    private GlyphLocations(FontTableReader loca, bool longFormat, int glyphCount)
    {
        _loca = loca;
        _longFormat = longFormat;
        GlyphCount = glyphCount;
    }

    /// <summary>loca 实际描述了的字形数（不超过 maxp 声明的字形数）。</summary>
    public int GlyphCount { get; }

    /// <summary>
    /// 建立并验证 loca 表。
    /// </summary>
    /// <param name="loca">loca 表。</param>
    /// <param name="indexToLocFormat">head 表的 indexToLocFormat。</param>
    /// <param name="declaredGlyphCount">maxp 声明的字形数。</param>
    /// <param name="glyfLength">glyf 表长度。</param>
    /// <exception cref="FontFormatException">连字形 0 都描述不了、偏移递减或超出 glyf。</exception>
    public static GlyphLocations Create(FontTableReader loca, int indexToLocFormat, int declaredGlyphCount, int glyfLength)
    {
        var longFormat = indexToLocFormat == 1;
        var entryCount = loca.Length / (longFormat ? 4 : 2);
        var glyphCount = Math.Min(declaredGlyphCount, entryCount - 1);
        if (glyphCount < 1)
        {
            throw new FontFormatException($"The 'loca' table ({loca.Length} bytes) does not describe any glyph.");
        }

        var locations = new GlyphLocations(loca, longFormat, glyphCount);
        long previous = 0;
        for (var i = 0; i <= glyphCount; i++)
        {
            var offset = locations.ReadOffset(i);
            if (offset < previous)
            {
                throw new FontFormatException($"The 'loca' table is not ascending at glyph {i} ({offset} after {previous}).");
            }

            previous = offset;
        }

        if (previous > glyfLength)
        {
            throw new FontFormatException($"The 'loca' table points to offset {previous}, past the end of the {glyfLength}-byte 'glyf' table.");
        }

        return locations;
    }

    /// <summary>
    /// 字形 <paramref name="glyph"/> 在 glyf 表里的区间。
    /// </summary>
    /// <param name="glyph">字形编号，0 到 <see cref="GlyphCount"/> - 1。</param>
    /// <param name="offset">起点。</param>
    /// <param name="length">长度；0 表示没有轮廓。</param>
    public void GetRange(int glyph, out long offset, out long length)
    {
        offset = ReadOffset(glyph);
        length = ReadOffset(glyph + 1) - offset;
    }

    private long ReadOffset(int index) =>
        _longFormat ? _loca.ReadUInt32(4L * index) : 2L * _loca.ReadUInt16(2L * index);
}
