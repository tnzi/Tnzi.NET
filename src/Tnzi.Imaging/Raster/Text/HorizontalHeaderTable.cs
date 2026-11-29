namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// hhea 表里用到的字段（OpenType 规范「hhea - Horizontal Header Table」）。
/// </summary>
/// <param name="Ascender">上升线（字体单位，基线以上为正）。</param>
/// <param name="Descender">下降线（字体单位，基线以下为负）。</param>
/// <param name="NumberOfHMetrics">hmtx 里完整（前进宽度 + 左侧距）记录的条数。</param>
internal readonly record struct HorizontalHeaderTable(short Ascender, short Descender, int NumberOfHMetrics)
{
    /// <summary>hhea 表的固定长度。</summary>
    public const int Size = 36;

    private const int AscenderOffset = 4;
    private const int DescenderOffset = 6;
    private const int NumberOfHMetricsOffset = 34;

    /// <summary>
    /// 解析 hhea 表。
    /// </summary>
    /// <exception cref="FontFormatException">表太短。</exception>
    public static HorizontalHeaderTable Read(FontTableReader table)
    {
        if (table.Length < Size)
        {
            throw new FontFormatException($"The 'hhea' table is {table.Length} bytes; {Size} are required.");
        }

        return new HorizontalHeaderTable(table.ReadInt16(AscenderOffset), table.ReadInt16(DescenderOffset), table.ReadUInt16(NumberOfHMetricsOffset));
    }
}
