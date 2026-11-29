namespace Tnzi.Imaging.Tests;

/// <summary>
/// 加入字体、按家族归组、按名称查找、按风格挑字面，以及对不是 TrueType 轮廓字体的拒绝。
/// </summary>
public class FontCollectionTests
{
    /// <summary>粗体字面用 unitsPerEm 2000：同样的字形量出来宽度减半，测试据此分辨拿到的是哪个字面。</summary>
    private static byte[] Face(string family = "Test Sans", string subfamily = "Regular", int weight = 400, int fsSelection = 0x40, int macStyle = 0, int unitsPerEm = 1000, string? typographicFamily = null) =>
        TestFonts.Populate(new TestFontBuilder
        {
            FamilyName = family,
            SubfamilyName = subfamily,
            TypographicFamilyName = typographicFamily,
            WeightClass = weight,
            FsSelection = fsSelection,
            MacStyle = macStyle,
            UnitsPerEm = unitsPerEm
        }).Build();

    private static byte[] BoldFace(string family = "Test Sans") => Face(family, "Bold", weight: 700, fsSelection: 0x20, macStyle: 1, unitsPerEm: 2000);

    [Fact]
    public void Regular_and_bold_files_join_one_family_and_CreateFont_picks_by_style()
    {
        var collection = new FontCollection();
        collection.Add(Face());
        var added = collection.Add(BoldFace());

        collection.Families.Count.ShouldBe(1);
        added.Single().Name.ShouldBe("Test Sans");

        var family = collection.Families[0];
        var regular = family.CreateFont(1000f);
        var bold = family.CreateFont(1000f, FontStyle.Bold);
        regular.Style.ShouldBe(FontStyle.Regular);
        bold.Style.ShouldBe(FontStyle.Bold);
        regular.MeasureText("S").Width.ShouldBe(700f);
        bold.MeasureText("S").Width.ShouldBe(350f);
        bold.Family.ShouldBeSameAs(family);
    }

    [Theory]
    [InlineData(600, 0x40, 0)]
    [InlineData(400, 0x20, 0)]
    [InlineData(400, 0x40, 1)]
    public void Bold_is_recognised_by_weight_fsSelection_or_macStyle(int weight, int fsSelection, int macStyle)
    {
        var collection = new FontCollection();
        collection.Add(Face());
        collection.Add(Face(subfamily: "Bold", weight: weight, fsSelection: fsSelection, macStyle: macStyle, unitsPerEm: 2000));

        collection.Families[0].CreateFont(1000f, FontStyle.Bold).MeasureText("S").Width.ShouldBe(350f);
        collection.Families[0].CreateFont(1000f).MeasureText("S").Width.ShouldBe(700f);
    }

    [Fact]
    public void Bold_request_without_a_bold_face_falls_back_to_regular_without_synthetic_emboldening()
    {
        var family = TestFonts.LoadFamily(Face());

        var font = family.CreateFont(1000f, FontStyle.Bold);

        font.Style.ShouldBe(FontStyle.Regular);
        font.MeasureText("S").Width.ShouldBe(700f);
    }

    [Fact]
    public void Regular_request_with_only_a_bold_face_uses_the_bold_face()
    {
        TestFonts.LoadFamily(BoldFace()).CreateFont(1000f).Style.ShouldBe(FontStyle.Bold);
    }

    [Fact]
    public void Upright_normal_width_faces_win_over_italic_and_condensed_ones()
    {
        var collection = new FontCollection();
        collection.Add(Face(subfamily: "Bold Italic", weight: 700, fsSelection: 0x21, unitsPerEm: 4000));
        collection.Add(TestFonts.Populate(new TestFontBuilder { SubfamilyName = "Bold Condensed", WeightClass = 700, FsSelection = 0x20, WidthClass = 3, UnitsPerEm = 500 }).Build());
        collection.Add(BoldFace());
        collection.Add(Face(subfamily: "Italic", fsSelection: 0x01, unitsPerEm: 4000));
        collection.Add(Face());

        var family = collection.Families.Single();
        family.CreateFont(1000f, FontStyle.Bold).MeasureText("S").Width.ShouldBe(350f);
        family.CreateFont(1000f).MeasureText("S").Width.ShouldBe(700f);
    }

    [Fact]
    public void Collection_file_adds_all_its_faces()
    {
        var collection = new FontCollection();

        var sameFamily = collection.Add(TestFontBuilder.Collection(Face(), BoldFace()));

        sameFamily.Count.ShouldBe(1);
        sameFamily[0].CreateFont(1000f, FontStyle.Bold).MeasureText("S").Width.ShouldBe(350f);
        sameFamily[0].CreateFont(1000f).MeasureText("S").Width.ShouldBe(700f);

        var twoFamilies = collection.Add(TestFontBuilder.Collection(Face("Alpha Sans"), Face("Beta Sans")));
        twoFamilies.Select(f => f.Name).ShouldBe(["Alpha Sans", "Beta Sans"]);
        collection.Families.Count.ShouldBe(3);
    }

    [Fact]
    public void TryGet_is_case_insensitive_and_accepts_legacy_family_names()
    {
        var collection = new FontCollection();
        collection.Add(Face("Test Sans SemiBold", "SemiBold", weight: 600, typographicFamily: "Test Sans"));

        collection.TryGet("TEST SANS", out var family).ShouldBeTrue();
        family.Name.ShouldBe("Test Sans");
        collection.TryGet("test sans semibold", out var legacy).ShouldBeTrue();
        legacy.ShouldBeSameAs(family);
        collection.TryGet("Other Sans", out _).ShouldBeFalse();
        family.CreateFont(12f, FontStyle.Bold).Style.ShouldBe(FontStyle.Bold);
    }

    [Fact]
    public void Mac_Roman_names_are_decoded_when_there_are_no_Windows_names()
    {
        var bytes = TestFonts.Populate(new TestFontBuilder { FamilyName = "Café Sans", WindowsNames = false, MacNames = true }).Build();

        TestFonts.LoadFamily(bytes).Name.ShouldBe("Café Sans");
    }

    [Fact]
    public void Windows_names_are_preferred_over_Mac_names()
    {
        var bytes = TestFonts.Populate(new TestFontBuilder { FamilyName = "Düne Sans", MacNames = true }).Build();

        TestFonts.LoadFamily(bytes).Name.ShouldBe("Düne Sans");
    }

    [Fact]
    public void Add_copies_the_callers_bytes()
    {
        var bytes = TestFonts.StandardBytes();
        var family = TestFonts.LoadFamily(bytes);

        Array.Clear(bytes);

        family.CreateFont(1000f).MeasureText("S").Width.ShouldBe(700f);
    }

    [Fact]
    public void Add_reads_a_file_from_disk()
    {
        var path = Path.Combine(Path.GetTempPath(), $"tnzi-font-{Guid.NewGuid():N}.ttf");
        File.WriteAllBytes(path, TestFonts.StandardBytes());
        try
        {
            var collection = new FontCollection();
            collection.Add(path).Single().Name.ShouldBe("Test Sans");
            collection.TryGet("Test Sans", out var family).ShouldBeTrue();
            family.CreateFont(10f).HasGlyph('S').ShouldBeTrue();
        }
        finally
        {
            File.Delete(path);
        }

        Should.Throw<FileNotFoundException>(() => new FontCollection().Add(path));
    }

    [Fact]
    public void Fonts_with_CFF_outlines_are_rejected()
    {
        var builder = TestFonts.Populate(new TestFontBuilder { SfntVersion = 0x4F54544F });
        builder.OmittedTables.Add("glyf");
        builder.OmittedTables.Add("loca");
        builder.TableOverrides["CFF "] = new byte[64];

        Should.Throw<FontFormatException>(() => new FontCollection().Add(builder.Build())).Message.ShouldContain("CFF");
    }

    [Theory]
    [InlineData("cmap")]
    [InlineData("head")]
    [InlineData("hhea")]
    [InlineData("hmtx")]
    [InlineData("maxp")]
    [InlineData("name")]
    [InlineData("loca")]
    public void Fonts_missing_a_required_table_are_rejected(string table)
    {
        var builder = TestFonts.Standard();
        builder.OmittedTables.Add(table);

        Should.Throw<FontFormatException>(() => new FontCollection().Add(builder.Build()));
    }

    [Fact]
    public void Fonts_without_a_Unicode_character_map_are_rejected()
    {
        var bytes = TestFonts.Populate(new TestFontBuilder { WriteFormat4 = false, WriteFormat12 = false }).Build();

        Should.Throw<FontFormatException>(() => new FontCollection().Add(bytes)).Message.ShouldContain("character map");
    }

    [Fact]
    public void Fonts_without_any_family_name_are_rejected()
    {
        var bytes = TestFonts.Populate(new TestFontBuilder { WindowsNames = false, MacNames = false }).Build();

        Should.Throw<FontFormatException>(() => new FontCollection().Add(bytes)).Message.ShouldContain("family name");
    }

    [Fact]
    public void Data_that_is_not_a_font_is_rejected_and_nothing_is_added()
    {
        var collection = new FontCollection();

        Should.Throw<FontFormatException>(() => collection.Add([]));
        Should.Throw<FontFormatException>(() => collection.Add([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52]));
        Should.Throw<FontFormatException>(() => collection.Add(new byte[4096]));
        Should.Throw<ArgumentNullException>(() => collection.Add((byte[])null!));

        collection.Families.ShouldBeEmpty();
    }

    [Fact]
    public void A_collection_with_one_broken_face_adds_nothing()
    {
        var broken = TestFonts.Standard();
        broken.OmittedTables.Add("cmap");
        var collection = new FontCollection();

        Should.Throw<FontFormatException>(() => collection.Add(TestFontBuilder.Collection(Face(), broken.Build())));

        collection.Families.ShouldBeEmpty();
    }
}
