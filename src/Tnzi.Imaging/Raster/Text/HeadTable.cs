namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// head 表里用到的字段（OpenType 规范「head - Font Header Table」）。
/// </summary>
/// <param name="UnitsPerEm">每 em 的字体单位数，16-16384。</param>
/// <param name="IndexToLocFormat">loca 表格式：0 = 16 位（偏移除以 2），1 = 32 位。</param>
/// <param name="MacStyle">macStyle 位：bit 0 粗体，bit 1 斜体。</param>
internal readonly record struct HeadTable(int UnitsPerEm, int IndexToLocFormat, ushort MacStyle)
{
    /// <summary>head 表版本 1.0 的固定长度。</summary>
    public const int Size = 54;

    private const int UnitsPerEmOffset = 18;
    private const int MacStyleOffset = 44;
    private const int IndexToLocFormatOffset = 50;

    /// <summary>规范规定的 unitsPerEm 下限。</summary>
    private const int MinUnitsPerEm = 16;

    /// <summary>规范规定的 unitsPerEm 上限。</summary>
    private const int MaxUnitsPerEm = 16384;

    private const ushort MacStyleBold = 0x0001;
    private const ushort MacStyleItalic = 0x0002;

    /// <summary>macStyle 的粗体位。</summary>
    public bool IsBold => (MacStyle & MacStyleBold) != 0;

    /// <summary>macStyle 的斜体位。</summary>
    public bool IsItalic => (MacStyle & MacStyleItalic) != 0;

    /// <summary>
    /// 解析 head 表。
    /// </summary>
    /// <exception cref="FontFormatException">表太短、unitsPerEm 不在 16-16384、indexToLocFormat 不是 0 或 1。</exception>
    public static HeadTable Read(FontTableReader table)
    {
        if (table.Length < Size)
        {
            throw new FontFormatException($"The 'head' table is {table.Length} bytes; {Size} are required.");
        }

        // unitsPerEm 是所有坐标换算的除数：0 会让缩放变成无穷大，离谱的值会让坐标失去意义。
        int unitsPerEm = table.ReadUInt16(UnitsPerEmOffset);
        if (unitsPerEm is < MinUnitsPerEm or > MaxUnitsPerEm)
        {
            throw new FontFormatException($"The font's unitsPerEm is {unitsPerEm}; {MinUnitsPerEm} to {MaxUnitsPerEm} are valid.");
        }

        int indexToLocFormat = table.ReadInt16(IndexToLocFormatOffset);
        if (indexToLocFormat is not (0 or 1))
        {
            throw new FontFormatException($"The font's indexToLocFormat is {indexToLocFormat}; only 0 and 1 are defined.");
        }

        return new HeadTable(unitsPerEm, indexToLocFormat, table.ReadUInt16(MacStyleOffset));
    }
}
