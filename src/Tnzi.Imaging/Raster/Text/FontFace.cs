namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// 一个完整载入的 TrueType 字面：度量、字符映射与字形轮廓，都已验证、可直接使用。
/// </summary>
/// <remarks>
/// <para>
/// 载入时验证的是结构：head、hhea、maxp、hmtx 的长度与取值，选出并检查一张 Unicode cmap 子表，
/// 把 loca 全部偏移验证一遍。字形轮廓按需解析（<see cref="GetOutline"/>），每次都在边界之内。
/// </para>
/// <para>
/// 字形编号的约定：cmap 映射出的编号若不小于 <see cref="GlyphCount"/>（字体声明的字形比 loca 描述的多，
/// 或 cmap 本身指错），按「没有字形」处理，返回 0（.notdef）。
/// </para>
/// <para>不可变，线程安全：只读一份不再改动的字体数据。</para>
/// </remarks>
internal sealed class FontFace
{
    /// <summary>maxp 表里 numGlyphs 所在位置（版本 0.5 与 1.0 都有）。</summary>
    private const int MaxpNumGlyphsOffset = 4;

    private readonly CharacterMap _characterMap;
    private readonly HorizontalMetricsTable _metrics;
    private readonly GlyphOutlineReader _outlines;

    private FontFace(int unitsPerEm, int ascender, int descender, int glyphCount, CharacterMap characterMap, HorizontalMetricsTable metrics, GlyphOutlineReader outlines)
    {
        UnitsPerEm = unitsPerEm;
        Ascender = ascender;
        Descender = descender;
        GlyphCount = glyphCount;
        _characterMap = characterMap;
        _metrics = metrics;
        _outlines = outlines;
    }

    /// <summary>每 em 的字体单位数。</summary>
    public int UnitsPerEm { get; }

    /// <summary>行框的上升线（字体单位）：hhea 的 ascender，或在 USE_TYPO_METRICS 置位时取 OS/2 的 sTypoAscender。</summary>
    public int Ascender { get; }

    /// <summary>行框的下降线（字体单位，通常为负）：hhea 的 descender，或 OS/2 的 sTypoDescender。</summary>
    public int Descender { get; }

    /// <summary>可用的字形数。</summary>
    public int GlyphCount { get; }

    /// <summary>
    /// 载入并验证 <paramref name="data"/> 里 <paramref name="faceOffset"/> 处的字面。
    /// </summary>
    /// <param name="data">整个字体文件。</param>
    /// <param name="faceOffset">字面表目录的偏移（单个字体为 0）。</param>
    /// <exception cref="FontFormatException">不是 TrueType 轮廓字体，或结构损坏。</exception>
    public static FontFace Load(byte[] data, long faceOffset)
    {
        Check.NotNull(data);

        TableDirectory directory;
        using (var reader = new FontSourceReader(data))
        {
            directory = TableDirectory.Read(reader, faceOffset);
        }

        directory.EnsureTrueTypeOutlines();

        var head = HeadTable.Read(Table(data, directory, TableTags.Head));
        var hhea = HorizontalHeaderTable.Read(Table(data, directory, TableTags.HorizontalHeader));
        var os2 = directory.TryGet(TableTags.Os2, out var os2Record)
            ? Os2Table.Read(new FontTableReader(data, os2Record.Offset, os2Record.Length, "OS/2"))
            : Os2Table.Missing;

        var maxp = Table(data, directory, TableTags.MaximumProfile);
        int declaredGlyphs = maxp.ReadUInt16(MaxpNumGlyphsOffset);
        if (declaredGlyphs == 0)
        {
            throw new FontFormatException("The font declares no glyphs.");
        }

        var glyf = Table(data, directory, TableTags.GlyphData);
        var locations = GlyphLocations.Create(Table(data, directory, TableTags.IndexToLocation), head.IndexToLocFormat, declaredGlyphs, glyf.Length);
        var metrics = HorizontalMetricsTable.Create(Table(data, directory, TableTags.HorizontalMetrics), hhea.NumberOfHMetrics, locations.GlyphCount);
        var characterMap = CharacterMap.Read(Table(data, directory, TableTags.CharacterMap));

        var useTypo = os2.UseTypoMetrics;
        var ascender = useTypo ? os2.TypoAscender!.Value : hhea.Ascender;
        var descender = useTypo ? os2.TypoDescender!.Value : hhea.Descender;

        return new FontFace(head.UnitsPerEm, ascender, descender, locations.GlyphCount, characterMap, metrics, new GlyphOutlineReader(glyf, locations));
    }

    /// <summary>
    /// 码位对应的字形编号；没有映射（或映射到不存在的字形）时为 0。
    /// </summary>
    public int GetGlyphIndex(int codePoint)
    {
        var glyph = _characterMap.GetGlyphIndex(codePoint);
        return glyph < GlyphCount ? glyph : 0;
    }

    /// <summary>
    /// 字形的前进宽度（字体单位）。
    /// </summary>
    public int GetAdvanceWidth(int glyph) => _metrics.GetAdvanceWidth(glyph);

    /// <summary>
    /// 字形的轮廓（字体单位）。
    /// </summary>
    /// <exception cref="FontFormatException">字形数据损坏或超过上限。</exception>
    public GlyphOutline GetOutline(int glyph) => _outlines.Read(glyph);

    private static FontTableReader Table(byte[] data, TableDirectory directory, uint tag)
    {
        var record = directory.Require(tag);
        return new FontTableReader(data, record.Offset, record.Length, TableTags.ToText(tag));
    }
}
