using System.Buffers.Binary;
using System.Text;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 测试专用：在内存里写一个小 TrueType 字体（head、hhea、maxp、hmtx、cmap 格式 4 与 12、loca、glyf、name、OS/2），
/// 字形是已知的几何形状，测试因此能精确断言轮廓坐标。也能写 TrueType 集合（.ttc）。
/// </summary>
/// <remarks>
/// 为了构造攻击样本，几乎每个字段都能覆盖：字形数、hmtx 条数、整张表替换或删除。
/// </remarks>
internal sealed class TestFontBuilder
{
    private readonly List<TestGlyph> _glyphs = [];
    private readonly SortedDictionary<int, int> _characterMap = [];

    /// <summary>新建一个构建器；字形 0（.notdef）是一个 100..400 的方框，宽 500。</summary>
    public TestFontBuilder()
    {
        _glyphs.Add(TestGlyph.Simple(500, TestGlyph.Square(100, 0, 300)));
    }

    public string FamilyName { get; init; } = "Test Sans";

    public string SubfamilyName { get; init; } = "Regular";

    /// <summary>排版家族名（name ID 16）；null 表示不写。</summary>
    public string? TypographicFamilyName { get; init; }

    /// <summary>是否写 Windows（平台 3）名称。</summary>
    public bool WindowsNames { get; init; } = true;

    /// <summary>是否写 Macintosh（平台 1，Mac Roman）名称。</summary>
    public bool MacNames { get; init; }

    public int UnitsPerEm { get; init; } = 1000;

    public int Ascender { get; init; } = 800;

    public int Descender { get; init; } = -200;

    public int WeightClass { get; init; } = 400;

    public int WidthClass { get; init; } = 5;

    public int FsSelection { get; init; } = 0x0040;

    public int MacStyle { get; init; }

    public int TypoAscender { get; init; } = 700;

    public int TypoDescender { get; init; } = -300;

    /// <summary>loca 用长格式（32 位）还是短格式（16 位）。</summary>
    public bool LongLoca { get; init; } = true;

    public bool WriteFormat4 { get; init; } = true;

    public bool WriteFormat12 { get; init; } = true;

    /// <summary>覆盖 maxp 的 numGlyphs。</summary>
    public int? NumGlyphsOverride { get; init; }

    /// <summary>覆盖 hhea 的 numberOfHMetrics。</summary>
    public int? NumberOfHMetricsOverride { get; init; }

    /// <summary>sfnt 版本标签。</summary>
    public uint SfntVersion { get; init; } = 0x00010000;

    /// <summary>整张替换的表（标签 → 内容）。</summary>
    public Dictionary<string, byte[]> TableOverrides { get; } = [];

    /// <summary>不写的表。</summary>
    public HashSet<string> OmittedTables { get; } = [];

    /// <summary>加一个字形，返回它的编号。</summary>
    public int AddGlyph(TestGlyph glyph)
    {
        _glyphs.Add(glyph);
        return _glyphs.Count - 1;
    }

    /// <summary>把码位映射到字形。</summary>
    public TestFontBuilder Map(int codePoint, int glyph)
    {
        _characterMap[codePoint] = glyph;
        return this;
    }

    /// <summary>写出字体文件。</summary>
    public byte[] Build()
    {
        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["head"] = Head(),
            ["hhea"] = Hhea(),
            ["maxp"] = Maxp(),
            ["OS/2"] = Os2(),
            ["hmtx"] = Hmtx(),
            ["cmap"] = Cmap(),
            ["name"] = Name()
        };

        var (loca, glyf) = LocaAndGlyf();
        tables["loca"] = loca;
        tables["glyf"] = glyf;

        foreach (var (tag, data) in TableOverrides)
        {
            tables[tag] = data;
        }

        foreach (var tag in OmittedTables)
        {
            tables.Remove(tag);
        }

        return WriteSfnt(SfntVersion, tables);
    }

    /// <summary>
    /// 把几个字体打包成 TrueType 集合（各字面的表不共享，偏移改成相对整个文件）。
    /// </summary>
    public static byte[] Collection(params byte[][] fonts)
    {
        var output = new List<byte>();
        WriteUInt32(output, 0x74746366);
        WriteUInt16(output, 1);
        WriteUInt16(output, 0);
        WriteUInt32(output, (uint)fonts.Length);
        output.AddRange(new byte[4 * fonts.Length]);

        for (var i = 0; i < fonts.Length; i++)
        {
            Pad(output);
            var baseOffset = output.Count;
            var font = (byte[])fonts[i].Clone();
            var tableCount = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
            for (var t = 0; t < tableCount; t++)
            {
                var at = 12 + (16 * t) + 8;
                var offset = BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(at));
                BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(at), offset + (uint)baseOffset);
            }

            output.AddRange(font);
            var offsetAt = 12 + (4 * i);
            output[offsetAt] = (byte)(baseOffset >> 24);
            output[offsetAt + 1] = (byte)(baseOffset >> 16);
            output[offsetAt + 2] = (byte)(baseOffset >> 8);
            output[offsetAt + 3] = (byte)baseOffset;
        }

        return [.. output];
    }

    /// <summary>
    /// 在单个字体（不是集合）里找一张表的偏移与长度，供测试就地篡改。
    /// </summary>
    public static (int Offset, int Length) FindTable(byte[] font, string tag)
    {
        var tableCount = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        var wanted = BinaryPrimitives.ReadUInt32BigEndian(Encoding.ASCII.GetBytes(tag.PadRight(4)));
        for (var t = 0; t < tableCount; t++)
        {
            var at = 12 + (16 * t);
            if (BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(at)) == wanted)
            {
                return ((int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(at + 8)), (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(at + 12)));
            }
        }

        throw new ArgumentException($"The font has no '{tag}' table.");
    }

    /// <summary>
    /// 写一个 sfnt 容器：12 字节偏移表、按标签排序的表记录，各表 4 字节对齐。
    /// </summary>
    public static byte[] WriteSfnt(uint sfntVersion, IReadOnlyDictionary<string, byte[]> tables)
    {
        var output = new List<byte>();
        WriteUInt32(output, sfntVersion);
        WriteUInt16(output, tables.Count);
        WriteUInt16(output, 0);
        WriteUInt16(output, 0);
        WriteUInt16(output, 0);

        var offset = 12 + (16 * tables.Count);
        var bodies = new List<byte>();
        foreach (var (tag, data) in tables.OrderBy(t => t.Key, StringComparer.Ordinal))
        {
            output.AddRange(Encoding.ASCII.GetBytes(tag.PadRight(4)));
            WriteUInt32(output, 0);
            WriteUInt32(output, (uint)(offset + bodies.Count));
            WriteUInt32(output, (uint)data.Length);
            bodies.AddRange(data);
            Pad(bodies);
        }

        output.AddRange(bodies);
        return [.. output];
    }

    private byte[] Head()
    {
        var output = new List<byte>();
        WriteUInt32(output, 0x00010000); // version
        WriteUInt32(output, 0x00010000); // fontRevision
        WriteUInt32(output, 0); // checksumAdjustment
        WriteUInt32(output, 0x5F0F3CF5); // magicNumber
        WriteUInt16(output, 0x000B); // flags
        WriteUInt16(output, UnitsPerEm);
        output.AddRange(new byte[16]); // created, modified
        WriteUInt16(output, 0); // xMin
        WriteUInt16(output, (ushort)(short)Descender); // yMin
        WriteUInt16(output, UnitsPerEm); // xMax
        WriteUInt16(output, Ascender); // yMax
        WriteUInt16(output, MacStyle);
        WriteUInt16(output, 8); // lowestRecPPEM
        WriteUInt16(output, 2); // fontDirectionHint
        WriteUInt16(output, LongLoca ? 1 : 0);
        WriteUInt16(output, 0); // glyphDataFormat
        return [.. output];
    }

    private byte[] Hhea()
    {
        var output = new List<byte>();
        WriteUInt32(output, 0x00010000);
        WriteUInt16(output, (ushort)(short)Ascender);
        WriteUInt16(output, (ushort)(short)Descender);
        WriteUInt16(output, 0); // lineGap
        WriteUInt16(output, _glyphs.Max(g => g.Advance));
        output.AddRange(new byte[22]); // minLSB .. metricDataFormat
        WriteUInt16(output, NumberOfHMetricsOverride ?? _glyphs.Count);
        return [.. output];
    }

    private byte[] Maxp()
    {
        var output = new List<byte>();
        WriteUInt32(output, 0x00005000); // version 0.5
        WriteUInt16(output, NumGlyphsOverride ?? _glyphs.Count);
        return [.. output];
    }

    private byte[] Os2()
    {
        var output = new List<byte>();
        WriteUInt16(output, 4); // version
        WriteUInt16(output, 500); // xAvgCharWidth
        WriteUInt16(output, WeightClass);
        WriteUInt16(output, WidthClass);
        output.AddRange(new byte[62 - output.Count]); // fsType .. achVendID
        WriteUInt16(output, FsSelection);
        WriteUInt16(output, 0x20); // usFirstCharIndex
        WriteUInt16(output, 0xFFFF); // usLastCharIndex
        WriteUInt16(output, (ushort)(short)TypoAscender);
        WriteUInt16(output, (ushort)(short)TypoDescender);
        WriteUInt16(output, 0); // sTypoLineGap
        WriteUInt16(output, Ascender); // usWinAscent
        WriteUInt16(output, -Descender); // usWinDescent
        output.AddRange(new byte[96 - output.Count]); // code page ranges .. usMaxContext
        return [.. output];
    }

    private byte[] Hmtx()
    {
        var output = new List<byte>();
        var count = Math.Min(NumberOfHMetricsOverride ?? _glyphs.Count, _glyphs.Count);
        for (var i = 0; i < _glyphs.Count; i++)
        {
            if (i < count)
            {
                WriteUInt16(output, _glyphs[i].Advance);
            }

            WriteUInt16(output, 0); // lsb
        }

        return [.. output];
    }

    private byte[] Cmap()
    {
        var subtables = new List<(ushort Platform, ushort Encoding, byte[] Data)>();
        if (WriteFormat4)
        {
            var format4 = CmapFormat4(_characterMap.Where(m => m.Key <= 0xFFFF).ToList());
            subtables.Add((3, 1, format4));
        }

        if (WriteFormat12)
        {
            subtables.Add((3, 10, CmapFormat12([.. _characterMap])));
        }

        var output = new List<byte>();
        WriteUInt16(output, 0);
        WriteUInt16(output, subtables.Count);
        var offset = 4 + (8 * subtables.Count);
        var bodies = new List<byte>();
        foreach (var (platform, encoding, data) in subtables)
        {
            WriteUInt16(output, platform);
            WriteUInt16(output, encoding);
            WriteUInt32(output, (uint)(offset + bodies.Count));
            bodies.AddRange(data);
        }

        output.AddRange(bodies);
        return [.. output];
    }

    /// <summary>
    /// 格式 4：连续码位一段；段内字形也连续时用 idDelta，否则用 idRangeOffset 指进 glyphIdArray（两条路径都覆盖到）。
    /// </summary>
    private static byte[] CmapFormat4(List<KeyValuePair<int, int>> map)
    {
        var segments = new List<(int Start, int End, List<int> Glyphs)>();
        foreach (var (codePoint, glyph) in map)
        {
            if (segments.Count > 0 && segments[^1].End == codePoint - 1)
            {
                var last = segments[^1];
                last.Glyphs.Add(glyph);
                segments[^1] = (last.Start, codePoint, last.Glyphs);
            }
            else
            {
                segments.Add((codePoint, codePoint, [glyph]));
            }
        }

        segments.Add((0xFFFF, 0xFFFF, [0]));
        var segCount = segments.Count;

        var endCodes = new List<byte>();
        var startCodes = new List<byte>();
        var idDeltas = new List<byte>();
        var idRangeOffsets = new List<byte>();
        var glyphIds = new List<byte>();
        for (var i = 0; i < segCount; i++)
        {
            var (start, end, glyphs) = segments[i];
            WriteUInt16(endCodes, end);
            WriteUInt16(startCodes, start);
            var consecutive = glyphs.Select((g, k) => g - k).Distinct().Count() == 1;
            if (consecutive || start == 0xFFFF)
            {
                WriteUInt16(idDeltas, (ushort)((glyphs[0] - start) & 0xFFFF));
                WriteUInt16(idRangeOffsets, 0);
            }
            else
            {
                WriteUInt16(idDeltas, 0);

                // 从这个 idRangeOffset 字段到它的 glyphIdArray 元素的字节距离
                var distance = (2 * (segCount - i)) + glyphIds.Count;
                WriteUInt16(idRangeOffsets, distance);
                foreach (var glyph in glyphs)
                {
                    WriteUInt16(glyphIds, glyph);
                }
            }
        }

        var output = new List<byte>();
        WriteUInt16(output, 4);
        WriteUInt16(output, 16 + (8 * segCount) + glyphIds.Count);
        WriteUInt16(output, 0); // language
        WriteUInt16(output, segCount * 2);
        var entrySelector = (int)Math.Floor(Math.Log2(segCount));
        var searchRange = 2 * (1 << entrySelector);
        WriteUInt16(output, searchRange);
        WriteUInt16(output, entrySelector);
        WriteUInt16(output, (segCount * 2) - searchRange);
        output.AddRange(endCodes);
        WriteUInt16(output, 0); // reservedPad
        output.AddRange(startCodes);
        output.AddRange(idDeltas);
        output.AddRange(idRangeOffsets);
        output.AddRange(glyphIds);
        return [.. output];
    }

    private static byte[] CmapFormat12(List<KeyValuePair<int, int>> map)
    {
        var groups = new List<(int Start, int End, int Glyph)>();
        foreach (var (codePoint, glyph) in map)
        {
            if (groups.Count > 0 && groups[^1].End == codePoint - 1 && groups[^1].Glyph + (codePoint - groups[^1].Start) == glyph)
            {
                groups[^1] = (groups[^1].Start, codePoint, groups[^1].Glyph);
            }
            else
            {
                groups.Add((codePoint, codePoint, glyph));
            }
        }

        var output = new List<byte>();
        WriteUInt16(output, 12);
        WriteUInt16(output, 0);
        WriteUInt32(output, (uint)(16 + (12 * groups.Count)));
        WriteUInt32(output, 0); // language
        WriteUInt32(output, (uint)groups.Count);
        foreach (var (start, end, glyph) in groups)
        {
            WriteUInt32(output, (uint)start);
            WriteUInt32(output, (uint)end);
            WriteUInt32(output, (uint)glyph);
        }

        return [.. output];
    }

    private byte[] Name()
    {
        var records = new List<(ushort Platform, ushort Encoding, ushort Language, ushort NameId, byte[] Data)>();
        var names = new List<(ushort Id, string Value)> { (1, FamilyName), (2, SubfamilyName) };
        if (TypographicFamilyName is not null)
        {
            names.Add((16, TypographicFamilyName));
            names.Add((17, SubfamilyName));
        }

        foreach (var (id, value) in names)
        {
            if (MacNames)
            {
                records.Add((1, 0, 0, id, EncodeMacRoman(value)));
            }

            if (WindowsNames)
            {
                records.Add((3, 1, 0x0409, id, Encoding.BigEndianUnicode.GetBytes(value)));
            }
        }

        var output = new List<byte>();
        WriteUInt16(output, 0);
        WriteUInt16(output, records.Count);
        WriteUInt16(output, 6 + (12 * records.Count));
        var storage = new List<byte>();
        foreach (var (platform, encoding, language, nameId, data) in records)
        {
            WriteUInt16(output, platform);
            WriteUInt16(output, encoding);
            WriteUInt16(output, language);
            WriteUInt16(output, nameId);
            WriteUInt16(output, data.Length);
            WriteUInt16(output, storage.Count);
            storage.AddRange(data);
        }

        output.AddRange(storage);
        return [.. output];
    }

    /// <summary>Mac Roman 编码：ASCII 原样，é 与 ü 两个测试用到的字符查表。</summary>
    private static byte[] EncodeMacRoman(string value) =>
        [.. value.Select(c => c switch
        {
            'é' => (byte)0x8E,
            'ü' => (byte)0x9F,
            _ when c < 0x80 => (byte)c,
            _ => throw new ArgumentException($"No Mac Roman mapping for U+{(int)c:X4} in the test builder.")
        })];

    private (byte[] Loca, byte[] Glyf) LocaAndGlyf()
    {
        var loca = new List<byte>();
        var glyf = new List<byte>();
        foreach (var glyph in _glyphs)
        {
            WriteLocaEntry(loca, glyf.Count);
            glyf.AddRange(glyph.Data);
            if (!LongLoca && (glyf.Count & 1) != 0)
            {
                glyf.Add(0);
            }
        }

        WriteLocaEntry(loca, glyf.Count);
        return ([.. loca], [.. glyf]);
    }

    private void WriteLocaEntry(List<byte> loca, int offset)
    {
        if (LongLoca)
        {
            WriteUInt32(loca, (uint)offset);
        }
        else
        {
            WriteUInt16(loca, offset / 2);
        }
    }

    private static void Pad(List<byte> output)
    {
        while ((output.Count & 3) != 0)
        {
            output.Add(0);
        }
    }

    private static void WriteUInt16(List<byte> output, int value)
    {
        output.Add((byte)(value >> 8));
        output.Add((byte)value);
    }

    private static void WriteUInt32(List<byte> output, uint value)
    {
        output.Add((byte)(value >> 24));
        output.Add((byte)(value >> 16));
        output.Add((byte)(value >> 8));
        output.Add((byte)value);
    }
}
