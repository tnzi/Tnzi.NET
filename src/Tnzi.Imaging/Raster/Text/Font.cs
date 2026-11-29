using Tnzi.Imaging.Raster.Text;

namespace Tnzi.Imaging.Raster;

/// <summary>
/// 一个字面在某个字号下的字体：度量单行文字，把它变成 <see cref="VectorPath"/>。
/// </summary>
/// <remarks>
/// <para>
/// 排版是最简单的那种：一行、按 UTF-16 解出码位（代理对合成一个码位，落单的代理按 U+FFFD）、
/// 每个码位经 cmap 取一个字形、按 hmtx 的前进宽度依次排开。<b>没有字距调整（kern / GPOS），没有字形整形（GSUB）</b>：
/// 拉丁字母与中日韩文字这样排是对的；阿拉伯文、天城文这类需要连写或重排的文字排出来是错的。
/// 换行符等控制字符不换行，按普通码位处理。字体里没有的字符画 0 号字形（.notdef，通常是一个方框）。
/// </para>
/// <para>
/// 坐标是像素、y 向下，与 <see cref="VectorPath"/> 一致；字号是每 em 的像素数，缩放 = 字号 / unitsPerEm。
/// 行框从上升线到下降线（hhea，或在 USE_TYPO_METRICS 置位时取 OS/2 的 sTypo 度量），不含行距。
/// </para>
/// <para>不可变，线程安全。</para>
/// </remarks>
[ExperimentalApi(Reason = "Text rendering is a minimal TrueType reader and layout; its options may still change")]
public sealed class Font
{
    private readonly float _scale;

    internal Font(FontFamily family, FontFaceEntry entry, FontFace face, float size)
    {
        Family = Check.NotNull(family);
        Check.NotNull(entry);
        Face = Check.NotNull(face);
        Size = size;
        Style = entry.Description.IsBold ? FontStyle.Bold : FontStyle.Regular;
        _scale = size / face.UnitsPerEm;
    }

    /// <summary>所属家族。</summary>
    public FontFamily Family { get; }

    /// <summary>字号（像素/em）。</summary>
    public float Size { get; }

    /// <summary>实际用到的字面的风格：请求粗体而家族没有粗体字面时，这里是 <see cref="FontStyle.Regular"/>。</summary>
    public FontStyle Style { get; }

    /// <summary>完整载入的字面。</summary>
    internal FontFace Face { get; }

    /// <summary>行框高度（像素）：上升线到下降线。</summary>
    private float LineHeight => (Face.Ascender - Face.Descender) * _scale;

    /// <summary>
    /// 字体里有没有这个字符的字形（不算 .notdef）。
    /// </summary>
    /// <param name="codePoint">Unicode 码位；不在 0-0x10FFFF 内的一律没有。</param>
    public bool HasGlyph(int codePoint) => Face.GetGlyphIndex(codePoint) != 0;

    /// <summary>
    /// 量一行文字的大小。
    /// </summary>
    /// <param name="text">文字（一行）。</param>
    /// <returns>宽 = 各字前进宽度之和；高 = 行框高度（与文字内容无关，空字符串也一样高）。</returns>
    public SizeF MeasureText(string text)
    {
        Check.NotNull(text);
        return new SizeF(MeasureWidth(text), LineHeight);
    }

    /// <summary>
    /// 把一行文字变成矢量路径（非零环绕填充，字形里的洞与外轮廓绕向相反）。
    /// </summary>
    /// <param name="text">文字（一行）。</param>
    /// <param name="origin">定位点（像素）。</param>
    /// <param name="horizontal">定位点落在文字宽度的哪里：左边缘、中点或右边缘。</param>
    /// <param name="vertical">定位点落在行框的哪里：上升线、上升线与下降线的正中，或下降线。</param>
    /// <exception cref="ArgumentException">定位点不是有限数。</exception>
    /// <exception cref="ArgumentOutOfRangeException">对齐方式不是定义的值。</exception>
    /// <exception cref="FontFormatException">某个字形的数据损坏。</exception>
    public VectorPath CreateTextPath(string text, PointF origin, HorizontalAlignment horizontal = HorizontalAlignment.Left, VerticalAlignment vertical = VerticalAlignment.Top)
    {
        Check.NotNull(text);
        if (!float.IsFinite(origin.X) || !float.IsFinite(origin.Y))
        {
            throw new ArgumentException($"The origin must be finite; got ({origin.X}, {origin.Y}).", nameof(origin));
        }

        var startX = horizontal switch
        {
            HorizontalAlignment.Left => origin.X,
            HorizontalAlignment.Center => origin.X - (MeasureWidth(text) / 2f),
            HorizontalAlignment.Right => origin.X - MeasureWidth(text),
            _ => throw new ArgumentOutOfRangeException(nameof(horizontal), horizontal, "Unknown horizontal alignment.")
        };

        var ascender = Face.Ascender * _scale;
        var baselineY = vertical switch
        {
            VerticalAlignment.Top => origin.Y + ascender,
            VerticalAlignment.Center => origin.Y + ascender - (LineHeight / 2f),
            VerticalAlignment.Bottom => origin.Y + (Face.Descender * _scale),
            _ => throw new ArgumentOutOfRangeException(nameof(vertical), vertical, "Unknown vertical alignment.")
        };

        var builder = new PathBuilder(GlyphPathWriter.FlatteningTolerance);
        long advanceUnits = 0;
        var index = 0;
        while (index < text.Length)
        {
            var glyph = NextGlyph(text, ref index);
            GlyphPathWriter.Append(builder, Face.GetOutline(glyph), _scale, startX + (advanceUnits * _scale), baselineY);
            advanceUnits += Face.GetAdvanceWidth(glyph);
        }

        return builder.Build();
    }

    /// <inheritdoc />
    public override string ToString() => $"{Family.Name} {Style} {Size}px";

    private float MeasureWidth(string text)
    {
        // 先在字体单位上用整数累加，最后乘一次缩放：长文字不会累积浮点误差。
        long units = 0;
        var index = 0;
        while (index < text.Length)
        {
            units += Face.GetAdvanceWidth(NextGlyph(text, ref index));
        }

        return units * _scale;
    }

    /// <summary>从 <paramref name="index"/> 处解出一个码位（代理对合成一个），取它的字形，并把下标推过它。</summary>
    private int NextGlyph(string text, ref int index)
    {
        // 落单的代理解成 U+FFFD、只消耗一个 char：循环每轮至少前进一格。
        Rune.DecodeFromUtf16(text.AsSpan(index), out var rune, out var consumed);
        index += Math.Max(1, consumed);
        return Face.GetGlyphIndex(rune.Value);
    }
}
