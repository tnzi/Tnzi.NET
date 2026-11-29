namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// 一个字面的表目录：表标签到 <see cref="TableRecord"/> 的映射，只收偏移与长度都落在文件之内的记录。
/// </summary>
/// <remarks>
/// 依据 OpenType 规范「Table Directory」：12 字节的偏移表（sfntVersion、numTables 等）之后是 numTables 条
/// 16 字节记录（tag、checksum、offset、length）。校验和不验证：它防的是传输损坏，防不了恶意文件，
/// 而所有用到的偏移都会另行校验。越界的记录直接丢弃，只有用到它时才变成「缺表」错误：
/// 一张用不到的表坏了，不该让整个字体不能用。
/// </remarks>
internal sealed class TableDirectory
{
    private const int TableRecordSize = 16;

    private readonly Dictionary<uint, TableRecord> _tables;

    private TableDirectory(uint sfntVersion, Dictionary<uint, TableRecord> tables)
    {
        SfntVersion = sfntVersion;
        _tables = tables;
    }

    /// <summary>sfnt 版本标签（<see cref="TableTags.TrueTypeVersion"/>、<see cref="TableTags.AppleTrueType"/> 等）。</summary>
    public uint SfntVersion { get; }

    /// <summary>
    /// 读 <paramref name="faceOffset"/> 处的表目录。
    /// </summary>
    /// <exception cref="FontFormatException">不是 sfnt 字体、表数为 0 或超过上限、目录被截断。</exception>
    public static TableDirectory Read(FontSourceReader reader, long faceOffset)
    {
        var header = reader.Read(faceOffset, SfntHeader.OffsetTableSize);
        var sfntVersion = BinaryPrimitives.ReadUInt32BigEndian(header);
        if (sfntVersion is not (TableTags.TrueTypeVersion or TableTags.AppleTrueType or TableTags.OpenTypeCff))
        {
            throw new FontFormatException($"The data is not a TrueType or OpenType font (signature 0x{sfntVersion:X8}).");
        }

        var tableCount = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(4));
        if (tableCount == 0 || tableCount > FontLimits.MaxTablesPerFace)
        {
            throw new FontFormatException($"The font declares {tableCount} tables; 1 to {FontLimits.MaxTablesPerFace} are accepted.");
        }

        var records = reader.Read(faceOffset + SfntHeader.OffsetTableSize, tableCount * TableRecordSize);
        var tables = new Dictionary<uint, TableRecord>(tableCount);
        for (var i = 0; i < tableCount; i++)
        {
            var record = records.AsSpan(i * TableRecordSize, TableRecordSize);
            var tag = BinaryPrimitives.ReadUInt32BigEndian(record);
            long offset = BinaryPrimitives.ReadUInt32BigEndian(record[8..]);
            long length = BinaryPrimitives.ReadUInt32BigEndian(record[12..]);

            // 偏移与长度都是 32 位无符号数：用 long 相加，不会回绕成一个看似合法的小数。
            if (offset + length > reader.Length)
            {
                continue;
            }

            // 重复的标签只认第一条：不让第二条记录悄悄替换掉已经校验过的那张表。
            tables.TryAdd(tag, new TableRecord(tag, offset, (int)length));
        }

        return new TableDirectory(sfntVersion, tables);
    }

    /// <summary>是否有这张表（且记录合法）。</summary>
    public bool Contains(uint tag) => _tables.ContainsKey(tag);

    /// <summary>取一张表的记录。</summary>
    public bool TryGet(uint tag, out TableRecord record) => _tables.TryGetValue(tag, out record);

    /// <summary>
    /// 取一张必需的表的记录。
    /// </summary>
    /// <exception cref="FontFormatException">没有这张表，或它的偏移、长度超出文件。</exception>
    public TableRecord Require(uint tag) =>
        _tables.TryGetValue(tag, out var record)
            ? record
            : throw new FontFormatException($"The font has no valid '{TableTags.ToText(tag)}' table.");

    /// <summary>
    /// 确认这是 TrueType 轮廓的字面：轮廓与排版要用的表都在。CFF 轮廓的字体在这里被拒绝。
    /// </summary>
    /// <exception cref="FontFormatException">是 CFF 轮廓，或缺少必需的表。</exception>
    public void EnsureTrueTypeOutlines()
    {
        if (!Contains(TableTags.GlyphData) && (SfntVersion == TableTags.OpenTypeCff || Contains(TableTags.Cff) || Contains(TableTags.Cff2)))
        {
            throw new FontFormatException("Fonts with CFF outlines are not supported; only TrueType (glyf) outlines are.");
        }

        Require(TableTags.GlyphData);
        Require(TableTags.IndexToLocation);
        Require(TableTags.Head);
        Require(TableTags.HorizontalHeader);
        Require(TableTags.HorizontalMetrics);
        Require(TableTags.MaximumProfile);
        Require(TableTags.CharacterMap);
    }
}
