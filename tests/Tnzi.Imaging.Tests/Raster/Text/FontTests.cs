namespace Tnzi.Imaging.Tests;

/// <summary>
/// 字体的载入、度量与轮廓：用几何已知的合成字体（<see cref="TestFonts"/>）精确断言坐标。
/// </summary>
/// <remarks>
/// 标准字体 unitsPerEm = 1000，字号 1000 时缩放为 1；上升线 800，原点 (0,0) 顶对齐时基线在 y = 800，
/// 字体坐标 (x, y) 落在像素 (x, 800 - y)。
/// </remarks>
public class FontTests
{
    private const float UnitScaleSize = 1000f;

    private static Font StandardFont(float size = UnitScaleSize, FontStyle style = FontStyle.Regular) =>
        TestFonts.LoadFamily(TestFonts.StandardBytes()).CreateFont(size, style);

    private static (float X, float Y)[] Points(PathFigure figure) => [.. figure.Points.ToArray().Select(p => (p.X, p.Y))];

    private static float SignedArea(PathFigure figure)
    {
        var points = figure.Points;
        var area = 0f;
        for (var i = 0; i < points.Length; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Length];
            area += (a.X * b.Y) - (b.X * a.Y);
        }

        return area / 2f;
    }

    [Fact]
    public void Square_glyph_becomes_one_closed_figure_at_exact_pixel_coordinates()
    {
        var path = StandardFont().CreateTextPath("S", PointF.Empty);

        path.Figures.Count.ShouldBe(1);
        path.Figures[0].IsClosed.ShouldBeTrue();
        Points(path.Figures[0]).ShouldBe([(100f, 800f), (100f, 300f), (600f, 300f), (600f, 800f)]);
    }

    [Fact]
    public void Scale_is_size_over_units_per_em()
    {
        var path = StandardFont(size: 20f).CreateTextPath("S", new PointF(10, 5));

        // 缩放 0.02：(100,0) → (12, 5 + 16)，(600,500) → (22, 5 + 6)
        Points(path.Figures[0]).ShouldBe([(12f, 21f), (12f, 11f), (22f, 11f), (22f, 21f)]);
    }

    [Fact]
    public void Glyph_with_a_hole_has_two_figures_of_opposite_winding()
    {
        var path = StandardFont().CreateTextPath("O", PointF.Empty);

        path.Figures.Count.ShouldBe(2);
        Points(path.Figures[0]).ShouldBe([(0f, 800f), (0f, 200f), (600f, 200f), (600f, 800f)]);
        Points(path.Figures[1]).ShouldBe([(150f, 650f), (450f, 650f), (450f, 350f), (150f, 350f)]);
        (SignedArea(path.Figures[0]) * SignedArea(path.Figures[1])).ShouldBeLessThan(0f);
    }

    [Fact]
    public void Composite_glyph_applies_scale_then_offset()
    {
        var path = StandardFont().CreateTextPath("C", PointF.Empty);

        // 正方形 (100,0)-(600,500) 缩放 0.5 → (50,0)-(300,250)，偏移 (50,60) → (100,60)-(350,310)
        Points(path.Figures[0]).ShouldBe([(100f, 740f), (100f, 490f), (350f, 490f), (350f, 740f)]);
    }

    [Fact]
    public void Composite_offset_is_scaled_only_with_scaled_component_offset()
    {
        var path = StandardFont().CreateTextPath("K", PointF.Empty);

        // 偏移 (100,100) 随 0.5 缩放成 (50,50)
        Points(path.Figures[0]).ShouldBe([(100f, 750f), (100f, 500f), (350f, 500f), (350f, 750f)]);
    }

    [Fact]
    public void Composite_with_separate_x_and_y_scale_and_word_arguments()
    {
        var path = StandardFont().CreateTextPath("X", PointF.Empty);

        Points(path.Figures[0]).ShouldBe([(150f, 800f), (150f, 550f), (900f, 550f), (900f, 800f)]);
    }

    [Fact]
    public void Composite_with_two_by_two_matrix_rotates_the_component()
    {
        var path = StandardFont().CreateTextPath("R", PointF.Empty);

        // x' = -y + 600，y' = x
        Points(path.Figures[0]).ShouldBe([(600f, 700f), (100f, 700f), (100f, 200f), (600f, 200f)]);
    }

    [Fact]
    public void Composite_aligned_by_point_numbers()
    {
        var path = StandardFont().CreateTextPath("P", PointF.Empty);

        // 第二个分量的点 0 (100,0) 对齐到组合字形的点 2 (600,500)：偏移 (500,500)
        path.Figures.Count.ShouldBe(2);
        Points(path.Figures[1]).ShouldBe([(600f, 300f), (600f, -200f), (1100f, -200f), (1100f, 300f)]);
    }

    [Fact]
    public void Contour_of_only_off_curve_points_starts_at_the_implied_midpoint()
    {
        var path = StandardFont().CreateTextPath("Q", PointF.Empty);

        var figure = path.Figures[0];
        figure.IsClosed.ShouldBeTrue();

        // 起笔在第一个与最后一个点的中点 (250,250)
        figure.Points[0].X.ShouldBe(250f);
        figure.Points[0].Y.ShouldBe(550f);

        // 四段二次曲线经过各边中点，极值在 125 与 875（字体单位）
        path.Bounds.Left.ShouldBe(125f, 0.5f);
        path.Bounds.Right.ShouldBe(875f, 0.5f);
        path.Bounds.Top.ShouldBe(800f - 875f, 0.5f);
        path.Bounds.Bottom.ShouldBe(800f - 125f, 0.5f);

        // 隐含的曲线上的点 (750,250) 必定是折线的一个顶点（它是第一段曲线的终点）
        figure.Points.ToArray().ShouldContain(new Vector2(750f, 550f));
    }

    [Fact]
    public void Contour_starting_off_curve_starts_at_its_last_on_curve_point()
    {
        var path = StandardFont().CreateTextPath("T", PointF.Empty);

        var figure = path.Figures[0];
        figure.Points[0].ShouldBe(new Vector2(0f, 800f));
        figure.Points[^1].ShouldBe(new Vector2(600f, 800f));

        // 控制点 (300,600) 的二次曲线顶点在 y = 300（字体单位）
        path.Bounds.Top.ShouldBe(500f, 0.5f);
        path.Bounds.Bottom.ShouldBe(800f, 0.001f);
    }

    [Fact]
    public void Glyphs_are_laid_out_by_their_advance_widths()
    {
        var path = StandardFont().CreateTextPath("SS", PointF.Empty);

        path.Figures.Count.ShouldBe(2);
        path.Figures[1].Points[0].ShouldBe(new Vector2(700f + 100f, 800f));
    }

    [Fact]
    public void Space_has_an_advance_but_no_figure()
    {
        var font = StandardFont();

        font.CreateTextPath(" ", PointF.Empty).Figures.ShouldBeEmpty();
        font.MeasureText(" S").Width.ShouldBe(950f);
        font.CreateTextPath(" S", PointF.Empty).Figures[0].Points[0].ShouldBe(new Vector2(350f, 800f));
    }

    [Fact]
    public void MeasureText_width_is_the_sum_of_advances_and_height_the_line_box()
    {
        var font = StandardFont(size: 20f);

        var size = font.MeasureText("SOC");

        size.Width.ShouldBe((700 + 700 + 600) * 0.02f, 0.0001f);
        size.Height.ShouldBe(1000 * 0.02f, 0.0001f);
        font.MeasureText(string.Empty).ShouldBe(new SizeF(0f, 20f));
    }

    [Fact]
    public void Line_box_uses_typo_metrics_only_when_use_typo_metrics_is_set()
    {
        var typo = TestFonts.Populate(new TestFontBuilder { FsSelection = 0x00C0, TypoAscender = 700, TypoDescender = -250 }).Build();
        var plain = TestFonts.Populate(new TestFontBuilder { FsSelection = 0x0040, TypoAscender = 700, TypoDescender = -250 }).Build();

        var typoFont = TestFonts.LoadFamily(typo).CreateFont(UnitScaleSize);
        typoFont.MeasureText("S").Height.ShouldBe(950f);
        typoFont.CreateTextPath("S", PointF.Empty).Figures[0].Points[0].ShouldBe(new Vector2(100f, 700f));

        TestFonts.LoadFamily(plain).CreateFont(UnitScaleSize).MeasureText("S").Height.ShouldBe(1000f);
    }

    [Theory]
    [InlineData(HorizontalAlignment.Left, VerticalAlignment.Top, 1100f, 1800f)]
    [InlineData(HorizontalAlignment.Center, VerticalAlignment.Center, 750f, 1300f)]
    [InlineData(HorizontalAlignment.Right, VerticalAlignment.Bottom, 400f, 800f)]
    [InlineData(HorizontalAlignment.Center, VerticalAlignment.Top, 750f, 1800f)]
    public void Origin_is_placed_on_the_requested_side_of_the_line_box(HorizontalAlignment horizontal, VerticalAlignment vertical, float expectedLeft, float expectedBaseline)
    {
        // "S" 宽 700、行框 [上升 800, 下降 -200]；原点 (1000,1000)。正方形左下角在笔位 + 100、基线上。
        var path = StandardFont().CreateTextPath("S", new PointF(1000f, 1000f), horizontal, vertical);

        path.Figures[0].Points[0].ShouldBe(new Vector2(expectedLeft, expectedBaseline));
    }

    [Fact]
    public void Missing_characters_render_the_notdef_glyph_with_its_advance()
    {
        var font = StandardFont();

        font.HasGlyph('Z').ShouldBeFalse();
        Points(font.CreateTextPath("Z", PointF.Empty).Figures[0]).ShouldBe([(100f, 800f), (100f, 500f), (400f, 500f), (400f, 800f)]);
        font.MeasureText("Z").Width.ShouldBe(500f);
    }

    [Fact]
    public void Surrogate_pairs_decode_to_one_code_point_and_lone_surrogates_to_the_replacement_character()
    {
        var font = StandardFont();

        font.HasGlyph(TestFonts.Emoji).ShouldBeTrue();
        font.MeasureText("\U0001F600").Width.ShouldBe(700f);
        font.CreateTextPath("\U0001F600", PointF.Empty).Figures.Count.ShouldBe(1);

        // 落单的高代理 → U+FFFD（字体里没有）→ .notdef 宽 500
        font.MeasureText("\uD800S").Width.ShouldBe(1200f);
        font.MeasureText("S\uDC00").Width.ShouldBe(1200f);
    }

    [Fact]
    public void HasGlyph_reports_mapped_characters_only()
    {
        var font = StandardFont();

        font.HasGlyph('S').ShouldBeTrue();
        font.HasGlyph('中').ShouldBeTrue();
        font.HasGlyph(' ').ShouldBeTrue();
        font.HasGlyph('s').ShouldBeFalse();
        font.HasGlyph(-1).ShouldBeFalse();
        font.HasGlyph(0x110000).ShouldBeFalse();
        font.HasGlyph(int.MaxValue).ShouldBeFalse();
    }

    [Fact]
    public void Format_4_alone_maps_the_basic_plane_including_idRangeOffset_segments()
    {
        // 'O'..'T' 是一段码位连续而字形不连续的分段，走 glyphIdArray
        var font = TestFonts.LoadFamily(TestFonts.Populate(new TestFontBuilder { WriteFormat12 = false }).Build()).CreateFont(UnitScaleSize);

        foreach (var c in "SOCQTPKXR 中")
        {
            font.HasGlyph(c).ShouldBeTrue($"U+{(int)c:X4}");
        }

        font.HasGlyph(TestFonts.Emoji).ShouldBeFalse();
        Points(font.CreateTextPath("P", PointF.Empty).Figures[0]).ShouldBe([(100f, 800f), (100f, 300f), (600f, 300f), (600f, 800f)]);
    }

    [Fact]
    public void Format_12_alone_maps_every_plane()
    {
        var font = TestFonts.LoadFamily(TestFonts.Populate(new TestFontBuilder { WriteFormat4 = false }).Build()).CreateFont(UnitScaleSize);

        font.HasGlyph('S').ShouldBeTrue();
        font.HasGlyph(TestFonts.Emoji).ShouldBeTrue();
        font.HasGlyph('Z').ShouldBeFalse();
    }

    [Fact]
    public void Short_loca_format_reads_the_same_outlines()
    {
        var font = TestFonts.LoadFamily(TestFonts.Populate(new TestFontBuilder { LongLoca = false }).Build()).CreateFont(UnitScaleSize);

        Points(font.CreateTextPath("C", PointF.Empty).Figures[0]).ShouldBe([(100f, 740f), (100f, 490f), (350f, 490f), (350f, 740f)]);
        Points(font.CreateTextPath("O", PointF.Empty).Figures[1]).ShouldBe([(150f, 650f), (450f, 650f), (450f, 350f), (150f, 350f)]);
    }

    [Fact]
    public void CreateFont_validates_size_and_style()
    {
        var family = TestFonts.LoadFamily(TestFonts.StandardBytes());

        foreach (var size in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, FontFamily.MaxFontSize * 2 })
        {
            Should.Throw<ArgumentOutOfRangeException>(() => family.CreateFont(size));
        }

        Should.Throw<ArgumentOutOfRangeException>(() => family.CreateFont(10f, (FontStyle)7));
        family.CreateFont(FontFamily.MaxFontSize).Size.ShouldBe(FontFamily.MaxFontSize);
    }

    [Fact]
    public void CreateTextPath_validates_its_arguments()
    {
        var font = StandardFont(size: 20f);

        Should.Throw<ArgumentNullException>(() => font.CreateTextPath(null!, PointF.Empty));
        Should.Throw<ArgumentNullException>(() => font.MeasureText(null!));
        Should.Throw<ArgumentException>(() => font.CreateTextPath("S", new PointF(float.NaN, 0)));
        Should.Throw<ArgumentOutOfRangeException>(() => font.CreateTextPath("S", PointF.Empty, (HorizontalAlignment)9));
        Should.Throw<ArgumentOutOfRangeException>(() => font.CreateTextPath("S", PointF.Empty, vertical: (VerticalAlignment)9));
    }

    [Fact]
    public void Font_is_safe_to_use_from_many_threads()
    {
        var font = StandardFont(size: 24f);
        var expected = font.CreateTextPath("SOCQ\U0001F600", new PointF(3, 4), HorizontalAlignment.Center, VerticalAlignment.Center).Bounds;

        Parallel.For(0, 200, _ =>
        {
            font.CreateTextPath("SOCQ\U0001F600", new PointF(3, 4), HorizontalAlignment.Center, VerticalAlignment.Center).Bounds.ShouldBe(expected);
        });
    }
}
