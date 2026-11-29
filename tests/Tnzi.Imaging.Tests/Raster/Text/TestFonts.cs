namespace Tnzi.Imaging.Tests;

/// <summary>
/// 测试用的标准合成字体：几何已知的字形，unitsPerEm 1000、上升线 800、下降线 -200。
/// </summary>
/// <remarks>
/// 字形（字体单位，y 向上）：
/// <list type="bullet">
/// <item>0 .notdef：(100,0) 起边长 300 的方框，宽 500。</item>
/// <item><see cref="Square"/>（'S'、U+1F600）：(100,0)-(600,500) 的正方形，宽 700。</item>
/// <item><see cref="Hole"/>（'O'、'中'）：(0,0)-(600,600) 的外框，里面 (150,150)-(450,450) 的反向洞，宽 700。</item>
/// <item><see cref="ScaledComposite"/>（'C'）：正方形缩放 0.5、偏移 (50,60)，宽 600。</item>
/// <item><see cref="AllOffCurve"/>（'Q'）：四个曲线外的点 (500,0)、(1000,500)、(500,1000)、(0,500)，宽 1000。</item>
/// <item><see cref="StartsOffCurve"/>（'T'）：(300,600) 曲线外、(600,0) 与 (0,0) 曲线上，宽 600。</item>
/// <item><see cref="PointMatched"/>（'P'）：正方形，再接一个按点对齐（组合点 2 对分量点 0）的正方形。</item>
/// <item><see cref="ScaledOffset"/>（'K'）：正方形缩放 0.5、偏移 (100,100) 带 SCALED_COMPONENT_OFFSET。</item>
/// <item><see cref="XyScaled"/>（'X'）：正方形 x 缩放 1.5、y 缩放 0.5，16 位参数。</item>
/// <item><see cref="Rotated"/>（'R'）：正方形经 2×2 矩阵 (0,1,-1,0) 旋转 90°、偏移 (600,0)。</item>
/// <item><see cref="Space"/>（' '）：没有轮廓，宽 250。</item>
/// </list>
/// </remarks>
internal static class TestFonts
{
    public const int Square = 1;
    public const int Hole = 2;
    public const int ScaledComposite = 3;
    public const int AllOffCurve = 4;
    public const int StartsOffCurve = 5;
    public const int PointMatched = 6;
    public const int ScaledOffset = 7;
    public const int XyScaled = 8;
    public const int Rotated = 9;
    public const int Space = 10;

    /// <summary>一个 U+1F600（只在 cmap 格式 12 里）的码位。</summary>
    public const int Emoji = 0x1F600;

    /// <summary>
    /// 带全部标准字形的默认构建器；要改字体级属性（名称、字重、度量）时 new 一个设好属性的构建器交给 <see cref="Populate"/>。
    /// </summary>
    public static TestFontBuilder Standard() => Populate(new TestFontBuilder());

    /// <summary>
    /// 往一个构建器里加入全部标准字形与映射。
    /// </summary>
    public static TestFontBuilder Populate(TestFontBuilder builder)
    {
        builder.AddGlyph(TestGlyph.Simple(700, TestGlyph.Square(100, 0, 500)));
        builder.AddGlyph(TestGlyph.Simple(
            700,
            [(0, 0, true), (0, 600, true), (600, 600, true), (600, 0, true)],
            [(150, 150, true), (450, 150, true), (450, 450, true), (150, 450, true)]));
        builder.AddGlyph(TestGlyph.Composite(600, new TestComponent(Square, 50, 60) { Scale = 0.5f }));
        builder.AddGlyph(TestGlyph.Simple(1000, [(500, 0, false), (1000, 500, false), (500, 1000, false), (0, 500, false)]));
        builder.AddGlyph(TestGlyph.Simple(600, [(300, 600, false), (600, 0, true), (0, 0, true)]));
        builder.AddGlyph(TestGlyph.Composite(1200, new TestComponent(Square), new TestComponent(Square, 2, 0) { XyValues = false }));
        builder.AddGlyph(TestGlyph.Composite(600, new TestComponent(Square, 100, 100) { Scale = 0.5f, ScaledOffset = true }));
        builder.AddGlyph(TestGlyph.Composite(1300, new TestComponent(Square) { XyScale = (1.5f, 0.5f), ForceWords = true }));
        builder.AddGlyph(TestGlyph.Composite(700, new TestComponent(Square, 600, 0) { TwoByTwo = (0f, 1f, -1f, 0f) }));
        builder.AddGlyph(TestGlyph.Empty(250));

        return builder
            .Map('S', Square)
            .Map(Emoji, Square)
            .Map('O', Hole)
            .Map('中', Hole)
            .Map('C', ScaledComposite)
            .Map('Q', AllOffCurve)
            .Map('T', StartsOffCurve)
            .Map('P', PointMatched)
            .Map('K', ScaledOffset)
            .Map('X', XyScaled)
            .Map('R', Rotated)
            .Map(' ', Space);
    }

    /// <summary>标准字体的字节。</summary>
    public static byte[] StandardBytes() => Standard().Build();

    /// <summary>
    /// 把字节加入一个新集合，取出唯一的家族。
    /// </summary>
    public static FontFamily LoadFamily(byte[] data)
    {
        var collection = new FontCollection();
        var families = collection.Add(data);
        families.Count.ShouldBe(1);
        return families[0];
    }
}
