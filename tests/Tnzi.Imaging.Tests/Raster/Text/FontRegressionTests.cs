using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 针对具体攻击形状的回归测试：每一条都是一个手工构造的恶意字体，断言它只以 <see cref="FontFormatException"/>
/// 失败（或被安全地容忍），而且很快结束、没有按声明的数量分配内存。
/// </summary>
public class FontRegressionTests
{
    private static readonly TimeSpan Quick = TimeSpan.FromSeconds(10);

    private static void ShouldFailToDraw(TestFontBuilder builder, string text, string messagePart)
    {
        var family = TestFonts.LoadFamily(builder.Build());
        var font = family.CreateFont(32f);
        var watch = Stopwatch.StartNew();

        Should.Throw<FontFormatException>(() => font.CreateTextPath(text, PointF.Empty)).Message.ShouldContain(messagePart);

        watch.Elapsed.ShouldBeLessThan(Quick);
    }

    private static byte[] Patch(byte[] font, string table, int offsetInTable, Action<Span<byte>> write)
    {
        var copy = (byte[])font.Clone();
        var (offset, _) = TestFontBuilder.FindTable(copy, table);
        write(copy.AsSpan(offset + offsetInTable));
        return copy;
    }

    [Fact]
    public void Composite_glyph_that_refers_to_itself_stops_at_the_depth_cap()
    {
        var builder = new TestFontBuilder();
        var self = builder.AddGlyph(TestGlyph.Composite(500, new TestComponent(1)));
        builder.Map('A', self);

        ShouldFailToDraw(builder, "A", "nested");
    }

    [Fact]
    public void Composite_glyphs_that_refer_to_each_other_stop_at_the_depth_cap()
    {
        var builder = new TestFontBuilder();
        var first = builder.AddGlyph(TestGlyph.Composite(500, new TestComponent(2)));
        builder.AddGlyph(TestGlyph.Composite(500, new TestComponent(first, 10, 0)));
        builder.Map('A', first);

        ShouldFailToDraw(builder, "A", "nested");
    }

    [Fact]
    public void Composite_fan_out_is_capped_by_the_component_count()
    {
        // 每层 64 个分量、4 层：没有分量总数上限时是 64^4 ≈ 1600 万次展开，而所有叶子都是空字形（点数上限拦不住）。
        var builder = new TestFontBuilder();
        var level = builder.AddGlyph(TestGlyph.Empty(0));
        for (var depth = 0; depth < 4; depth++)
        {
            var below = level;
            level = builder.AddGlyph(TestGlyph.Composite(500, [.. Enumerable.Range(0, 64).Select(_ => new TestComponent(below))]));
        }

        builder.Map('A', level);

        ShouldFailToDraw(builder, "A", "components");
    }

    [Fact]
    public void Loca_offset_past_the_end_of_glyf_is_rejected_when_the_font_is_added()
    {
        var font = TestFonts.StandardBytes();
        var (_, locaLength) = TestFontBuilder.FindTable(font, "loca");
        var patched = Patch(font, "loca", locaLength - 4, span => BinaryPrimitives.WriteUInt32BigEndian(span, 0x7FFF_FFF0));

        Should.Throw<FontFormatException>(() => new FontCollection().Add(patched)).Message.ShouldContain("past the end");
    }

    [Fact]
    public void Descending_loca_offsets_are_rejected_when_the_font_is_added()
    {
        var patched = Patch(TestFonts.StandardBytes(), "loca", 4 * 2, span => BinaryPrimitives.WriteUInt32BigEndian(span, 0));

        Should.Throw<FontFormatException>(() => new FontCollection().Add(patched)).Message.ShouldContain("ascending");
    }

    [Fact]
    public void Format_4_segment_whose_idRangeOffset_points_outside_the_table_maps_to_nothing()
    {
        // 一张只有格式 4 的 cmap：分段 'A'..'Z' 的 idRangeOffset = 0xFFFE，指向表外很远；最后是规范要求的 0xFFFF 分段。
        var cmap = new byte[]
        {
            0, 0, 0, 1, // version, numTables
            0, 3, 0, 1, 0, 0, 0, 12, // (3,1) at offset 12
            0, 4, 0, 32, 0, 0, // format 4, length 32, language
            0, 4, 0, 4, 0, 1, 0, 0, // segCountX2 = 4, searchRange, entrySelector, rangeShift
            0, (byte)'Z', 0xFF, 0xFF, // endCode
            0, 0, // reservedPad
            0, (byte)'A', 0xFF, 0xFF, // startCode
            0, 0, 0, 1, // idDelta
            0xFF, 0xFE, 0, 0 // idRangeOffset
        };
        var builder = TestFonts.Standard();
        builder.TableOverrides["cmap"] = cmap;
        var font = TestFonts.LoadFamily(builder.Build()).CreateFont(1000f);

        font.HasGlyph('A').ShouldBeFalse();
        font.HasGlyph('M').ShouldBeFalse();
        font.MeasureText("AM").Width.ShouldBe(1000f);
        font.CreateTextPath("AM", PointF.Empty).Figures.Count.ShouldBe(2);
    }

    [Fact]
    public void NumGlyphs_of_65535_with_tiny_tables_is_clamped_to_what_loca_describes()
    {
        var builder = TestFonts.Populate(new TestFontBuilder { NumGlyphsOverride = 65535 });
        builder.Map('W', 60000);
        var bytes = builder.Build();
        bytes.Length.ShouldBeLessThan(4096);

        var font = TestFonts.LoadFamily(bytes).CreateFont(1000f);

        font.HasGlyph('S').ShouldBeTrue();
        font.HasGlyph('W').ShouldBeFalse();
        font.MeasureText("SW").Width.ShouldBe(1200f);
        font.CreateTextPath("SW", PointF.Empty).Figures.Count.ShouldBe(2);
    }

    [Fact]
    public void Simple_glyph_declaring_more_points_than_the_cap_is_rejected_before_allocating_them()
    {
        // 一条轮廓、终点 60000：没有点数上限时会先为 60001 个点分配数组，然后才发现数据不够。
        var builder = new TestFontBuilder();
        var glyph = builder.AddGlyph(new TestGlyph(500, [0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0xEA, 0x60, 0, 0]));
        builder.Map('A', glyph);

        ShouldFailToDraw(builder, "A", "points");
    }

    [Fact]
    public void Composite_whose_components_together_exceed_the_point_cap_is_rejected()
    {
        // 一个 10000 个点的简单字形被引用两次：每个分量都合法，合起来超过 16384。
        var builder = new TestFontBuilder();
        var many = builder.AddGlyph(TestGlyph.Simple(500, [.. Enumerable.Range(0, 10000).Select(i => (i % 500, i / 500, true))]));
        var twice = builder.AddGlyph(TestGlyph.Composite(500, new TestComponent(many), new TestComponent(many, 0, 100)));
        builder.Map('A', many).Map('B', twice);
        var font = TestFonts.LoadFamily(builder.Build()).CreateFont(10f);

        font.CreateTextPath("A", PointF.Empty).Figures.Count.ShouldBe(1);
        Should.Throw<FontFormatException>(() => font.CreateTextPath("B", PointF.Empty)).Message.ShouldContain("points");
    }

    [Fact]
    public void Flag_repeat_past_the_last_point_is_rejected()
    {
        // 3 个点；第一个标志带 REPEAT、重复 5 次
        var builder = new TestFontBuilder();
        var glyph = builder.AddGlyph(new TestGlyph(500, [0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0x39, 5, 0, 0, 0]));
        builder.Map('A', glyph);

        ShouldFailToDraw(builder, "A", "repeats");
    }

    [Fact]
    public void Contour_end_points_that_do_not_increase_are_rejected()
    {
        var builder = new TestFontBuilder();
        var glyph = builder.AddGlyph(new TestGlyph(500, [0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3, 0, 3, 0, 0, 0x31, 0x31, 0x31, 0x31]));
        builder.Map('A', glyph);

        ShouldFailToDraw(builder, "A", "increasing");
    }

    [Fact]
    public void Component_anchored_on_a_point_that_does_not_exist_is_rejected()
    {
        var builder = TestFonts.Standard();
        var glyph = builder.AddGlyph(TestGlyph.Composite(500, new TestComponent(TestFonts.Square), new TestComponent(TestFonts.Square, 200, 0) { XyValues = false }));
        builder.Map('A', glyph);

        ShouldFailToDraw(builder, "A", "does not exist");
    }

    [Fact]
    public void Component_referring_to_a_glyph_past_the_end_is_rejected()
    {
        var builder = TestFonts.Standard();
        var glyph = builder.AddGlyph(TestGlyph.Composite(500, new TestComponent(5000)));
        builder.Map('A', glyph);

        ShouldFailToDraw(builder, "A", "refers to glyph 5000");
    }

    [Fact]
    public void Collection_declaring_a_million_faces_is_rejected_from_its_header()
    {
        var header = new byte[16];
        BinaryPrimitives.WriteUInt32BigEndian(header, 0x74746366);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(8), 1_000_000);

        Should.Throw<FontFormatException>(() => new FontCollection().Add(header)).Message.ShouldContain("1000000 faces");
    }

    [Fact]
    public void Collection_face_offset_outside_the_file_is_rejected()
    {
        var ttc = TestFontBuilder.Collection(TestFonts.StandardBytes());
        BinaryPrimitives.WriteUInt32BigEndian(ttc.AsSpan(12), 0xFFFF_FF00);

        Should.Throw<FontFormatException>(() => new FontCollection().Add(ttc));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    [InlineData(16385)]
    [InlineData(65535)]
    public void Units_per_em_outside_16_to_16384_is_rejected(int unitsPerEm)
    {
        var patched = Patch(TestFonts.StandardBytes(), "head", 18, span => BinaryPrimitives.WriteUInt16BigEndian(span, (ushort)unitsPerEm));

        Should.Throw<FontFormatException>(() => new FontCollection().Add(patched)).Message.ShouldContain("unitsPerEm");
    }

    [Fact]
    public void Table_record_pointing_outside_the_file_counts_as_a_missing_table()
    {
        var font = TestFonts.StandardBytes();
        var tableCount = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (var t = 0; t < tableCount; t++)
        {
            if (BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(12 + (16 * t))) == 0x68656164)
            {
                BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(12 + (16 * t) + 8), 0xFFFF_FFF0);
            }
        }

        Should.Throw<FontFormatException>(() => new FontCollection().Add(font)).Message.ShouldContain("'head'");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65535)]
    public void Table_count_of_zero_or_beyond_the_cap_is_rejected(int tableCount)
    {
        var font = TestFonts.StandardBytes();
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(4), (ushort)tableCount);

        Should.Throw<FontFormatException>(() => new FontCollection().Add(font)).Message.ShouldContain("tables");
    }

    [Fact]
    public void Format_12_with_a_huge_group_count_is_skipped_for_the_next_character_map()
    {
        // 子表顺序：格式 4 在前（3,1），格式 12 在后（3,10）；按偏好先试格式 12。
        var font = TestFonts.StandardBytes();
        var (cmapOffset, _) = TestFontBuilder.FindTable(font, "cmap");
        var format12Offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(cmapOffset + 4 + 8 + 4));
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(cmapOffset + format12Offset + 12), 0xFFFF_FFFF);

        var loaded = TestFonts.LoadFamily(font).CreateFont(10f);

        loaded.HasGlyph('S').ShouldBeTrue();
        loaded.HasGlyph(TestFonts.Emoji).ShouldBeFalse();
    }

    [Fact]
    public void Short_hmtx_is_padded_with_the_last_advance()
    {
        var fewer = TestFonts.Populate(new TestFontBuilder { NumberOfHMetricsOverride = 2 }).Build();
        var font = TestFonts.LoadFamily(fewer).CreateFont(1000f);
        font.MeasureText("S").Width.ShouldBe(700f);
        font.MeasureText("C").Width.ShouldBe(700f);

        var truncated = TestFonts.Standard();
        truncated.TableOverrides["hmtx"] = [0x01, 0xF4, 0, 0];
        TestFonts.LoadFamily(truncated.Build()).CreateFont(1000f).MeasureText("SOC").Width.ShouldBe(1500f);
    }

    [Fact]
    public void Name_table_larger_than_the_cap_is_rejected()
    {
        var builder = TestFonts.Standard();
        var name = new byte[(1024 * 1024) + 16];
        builder.TableOverrides["name"] = name;

        Should.Throw<FontFormatException>(() => new FontCollection().Add(builder.Build())).Message.ShouldContain("'name'");
    }

    [Fact]
    public void Name_records_pointing_outside_the_table_are_skipped()
    {
        // 一条家族名记录的偏移越界、一条正常
        var good = Encoding.BigEndianUnicode.GetBytes("Safe Sans");
        var name = new List<byte> { 0, 0, 0, 2, 0, 30 };
        name.AddRange([0, 3, 0, 1, 0x04, 0x09, 0, 1, 0, 20, 0xFF, 0x00]);
        name.AddRange([0, 3, 0, 1, 0x04, 0x09, 0, 1, 0, (byte)good.Length, 0, 0]);
        name.AddRange(good);
        var builder = TestFonts.Standard();
        builder.TableOverrides["name"] = [.. name];

        TestFonts.LoadFamily(builder.Build()).Name.ShouldBe("Safe Sans");
    }

    [Fact]
    public void Composite_layers_that_magnify_coordinates_past_16_bits_are_rejected()
    {
        // 8 层组合字形各放大约 2 倍（F2DOT14 的最大值 1.99994）：没有坐标范围检查时坐标被放大 256 倍。
        var builder = new TestFontBuilder();
        var level = builder.AddGlyph(TestGlyph.Simple(500, [(16000, 0, false), (-16000, 0, false), (16000, 10, false), (-16000, 10, false)]));
        for (var depth = 0; depth < 8; depth++)
        {
            level = builder.AddGlyph(TestGlyph.Composite(500, new TestComponent(level) { Scale = 1.99993896f }));
        }

        builder.Map('A', level);

        ShouldFailToDraw(builder, "A", "16-bit coordinate range");
    }

    [Fact]
    public void Simple_glyph_deltas_that_accumulate_past_16_bits_are_rejected()
    {
        var builder = new TestFontBuilder();
        var glyph = builder.AddGlyph(TestGlyph.Simple(500, [(30000, 0, true), (0, 0, true), (30000, 10, true)]));
        var points = builder.AddGlyph(new TestGlyph(500, ManyDeltas()));
        builder.Map('A', glyph).Map('B', points);
        var font = TestFonts.LoadFamily(builder.Build()).CreateFont(10f);

        font.CreateTextPath("A", PointF.Empty).Figures.Count.ShouldBe(1);
        Should.Throw<FontFormatException>(() => font.CreateTextPath("B", PointF.Empty)).Message.ShouldContain("16-bit coordinate range");

        // 一条轮廓 4 个点，x 增量都是 +30000：第三个点到了 90000
        static byte[] ManyDeltas()
        {
            var data = new List<byte> { 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3, 0, 0 };
            data.AddRange([0x21, 0x21, 0x21, 0x21]); // 在曲线上、x 为 16 位增量、y 不变
            for (var i = 0; i < 4; i++)
            {
                data.AddRange([0x75, 0x30]);
            }

            return [.. data];
        }
    }

    [Fact]
    public void Zigzag_off_curve_outline_that_would_flatten_into_millions_of_points_is_rejected_before_flattening()
    {
        // 审查给出的「轮廓炸弹」：unitsPerEm 16，16000 个全在曲线外、在 ±16000 之间来回的点。
        // 字号 20 时每段二次曲线都要展平成一百多段，整个字形两百多万个顶点（没有预算时）。
        var builder = new TestFontBuilder { UnitsPerEm = 16, Ascender = 12, Descender = -4 };
        var zigzag = builder.AddGlyph(TestGlyph.Simple(16, [.. Enumerable.Range(0, 16000).Select(i => (i % 2 == 0 ? 16000 : -16000, 0, false))]));
        builder.Map('A', zigzag);
        var font = TestFonts.LoadFamily(builder.Build()).CreateFont(20f);
        var watch = Stopwatch.StartNew();

        Should.Throw<FontFormatException>(() => font.CreateTextPath("AAAA", PointF.Empty)).Message.ShouldContain("flatten");

        watch.Elapsed.ShouldBeLessThan(Quick);
    }

    [Fact]
    public void Ordinary_glyphs_at_the_largest_font_size_stay_within_the_point_budget()
    {
        var font = TestFonts.LoadFamily(TestFonts.StandardBytes()).CreateFont(FontFamily.MaxFontSize);

        var path = font.CreateTextPath("SOCQTPKXR", PointF.Empty);

        path.Figures.Sum(f => f.Points.Length).ShouldBeLessThan(10_000);
    }
}
