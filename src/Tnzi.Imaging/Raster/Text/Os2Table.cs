namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// OS/2 表里用到的字段（OpenType 规范「OS/2 - OS/2 and Windows Metrics Table」）。
/// </summary>
/// <remarks>
/// OS/2 表可以没有（老式 Apple 字体），各版本长度也不同：字段按表实际长度能读到多少读多少，
/// 读不到的按「没有声明」处理，而不是拒绝整个字体。
/// </remarks>
/// <param name="WeightClass">usWeightClass，100-900；没有时为 400。</param>
/// <param name="WidthClass">usWidthClass，1-9，5 为正常宽度；没有时为 5。</param>
/// <param name="FsSelection">fsSelection 位。</param>
/// <param name="TypoAscender">sTypoAscender；表太短时为 null。</param>
/// <param name="TypoDescender">sTypoDescender；表太短时为 null。</param>
internal readonly record struct Os2Table(int WeightClass, int WidthClass, ushort FsSelection, short? TypoAscender, short? TypoDescender)
{
    /// <summary>正常字重。</summary>
    public const int NormalWeight = 400;

    /// <summary>正常宽度（usWidthClass 5 = Medium (normal)）。</summary>
    public const int NormalWidth = 5;

    /// <summary>OS/2 表缺失时的默认值。</summary>
    public static readonly Os2Table Missing = new(NormalWeight, NormalWidth, 0, null, null);

    private const int WeightClassOffset = 4;
    private const int WidthClassOffset = 6;
    private const int FsSelectionOffset = 62;
    private const int TypoAscenderOffset = 68;
    private const int TypoDescenderOffset = 70;

    private const ushort FsSelectionItalic = 0x0001;
    private const ushort FsSelectionBold = 0x0020;
    private const ushort FsSelectionUseTypoMetrics = 0x0080;
    private const ushort FsSelectionOblique = 0x0200;

    /// <summary>有的老字体把字重写成 1-9（意为 100-900）。</summary>
    private const int LegacyWeightScale = 100;

    /// <summary>fsSelection 的粗体位。</summary>
    public bool IsBold => (FsSelection & FsSelectionBold) != 0;

    /// <summary>fsSelection 的斜体或倾斜位。</summary>
    public bool IsItalic => (FsSelection & (FsSelectionItalic | FsSelectionOblique)) != 0;

    /// <summary>
    /// 行高是否应当取 sTypo 度量（fsSelection 的 USE_TYPO_METRICS 位，且表里确实有这两个字段）。
    /// </summary>
    public bool UseTypoMetrics => (FsSelection & FsSelectionUseTypoMetrics) != 0 && TypoAscender.HasValue && TypoDescender.HasValue;

    /// <summary>
    /// 解析 OS/2 表（或它的前缀）。
    /// </summary>
    public static Os2Table Read(FontTableReader table)
    {
        var weight = table.Contains(WeightClassOffset, 2) ? table.ReadUInt16(WeightClassOffset) : NormalWeight;
        if (weight is >= 1 and <= 9)
        {
            weight *= LegacyWeightScale;
        }

        var width = table.Contains(WidthClassOffset, 2) ? table.ReadUInt16(WidthClassOffset) : NormalWidth;
        var fsSelection = table.Contains(FsSelectionOffset, 2) ? table.ReadUInt16(FsSelectionOffset) : (ushort)0;
        short? typoAscender = table.Contains(TypoAscenderOffset, 2) ? table.ReadInt16(TypoAscenderOffset) : null;
        short? typoDescender = table.Contains(TypoDescenderOffset, 2) ? table.ReadInt16(TypoDescenderOffset) : null;

        return new Os2Table(weight, width, fsSelection, typoAscender, typoDescender);
    }
}
