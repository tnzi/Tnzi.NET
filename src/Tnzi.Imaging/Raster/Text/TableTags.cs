namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// 用到的 sfnt 表标签与文件签名（四个 ASCII 字符按大端拼成的 32 位整数，OpenType 规范「Table Directory」）。
/// </summary>
internal static class TableTags
{
    /// <summary>TrueType 轮廓字体的 sfnt 版本号 1.0。</summary>
    public const uint TrueTypeVersion = 0x00010000;

    /// <summary>'true'：老式 Apple TrueType 字体的签名，轮廓同样是 glyf。</summary>
    public const uint AppleTrueType = 0x74727565;

    /// <summary>'OTTO'：CFF 轮廓的 OpenType 字体，不支持。</summary>
    public const uint OpenTypeCff = 0x4F54544F;

    /// <summary>'ttcf'：TrueType 集合（.ttc）。</summary>
    public const uint Collection = 0x74746366;

    /// <summary>'head'：字体头。</summary>
    public const uint Head = 0x68656164;

    /// <summary>'hhea'：水平排版头。</summary>
    public const uint HorizontalHeader = 0x68686561;

    /// <summary>'hmtx'：水平度量（前进宽度）。</summary>
    public const uint HorizontalMetrics = 0x686D7478;

    /// <summary>'maxp'：最大值配置（字形数）。</summary>
    public const uint MaximumProfile = 0x6D617870;

    /// <summary>'cmap'：字符到字形的映射。</summary>
    public const uint CharacterMap = 0x636D6170;

    /// <summary>'loca'：字形在 glyf 表里的位置。</summary>
    public const uint IndexToLocation = 0x6C6F6361;

    /// <summary>'glyf'：TrueType 字形轮廓。</summary>
    public const uint GlyphData = 0x676C7966;

    /// <summary>'name'：名称（家族名、风格名）。</summary>
    public const uint Naming = 0x6E616D65;

    /// <summary>'OS/2'：字重、风格位、排版度量。</summary>
    public const uint Os2 = 0x4F532F32;

    /// <summary>'CFF '：CFF 轮廓，不支持。</summary>
    public const uint Cff = 0x43464620;

    /// <summary>'CFF2'：CFF2 轮廓（可变字体），不支持。</summary>
    public const uint Cff2 = 0x43464632;

    /// <summary>
    /// 把标签还原成四个字符，用于异常信息。
    /// </summary>
    public static string ToText(uint tag)
    {
        Span<char> chars = stackalloc char[4];
        for (var i = 0; i < 4; i++)
        {
            var c = (char)((tag >> (24 - (8 * i))) & 0xFF);
            chars[i] = c is >= ' ' and <= '~' ? c : '?';
        }

        return new string(chars);
    }
}
