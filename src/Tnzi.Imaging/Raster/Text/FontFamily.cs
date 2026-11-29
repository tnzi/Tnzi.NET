using Tnzi.Imaging.Raster.Text;

namespace Tnzi.Imaging.Raster;

/// <summary>
/// 一个字体家族：同一家族名下的若干字面（常规、粗体、斜体……）。由 <see cref="FontCollection"/> 或
/// <see cref="SystemFonts"/> 给出。
/// </summary>
/// <remarks>
/// <para>
/// 家族名取 name 表的排版家族名（ID 16），没有时取家族名（ID 1）：这样 SemiBold、Light 之类单独成「家族」的
/// 老式命名也归在同一个家族里。
/// </para>
/// <para>不可变，线程安全。向集合里追加同一家族的字面时，集合换上一个新的 <see cref="FontFamily"/> 实例，已拿到的实例不变。</para>
/// </remarks>
[ExperimentalApi(Reason = "Text rendering is a minimal TrueType reader and layout; its options may still change")]
public sealed class FontFamily
{
    /// <summary>字号上限（像素/em）：更大的字号对位图输出没有意义，只会产生巨大的坐标与路径。</summary>
    public const float MaxFontSize = 16384f;

    private readonly FontFaceEntry[] _faces;

    internal FontFamily(string name, FontFaceEntry[] faces)
    {
        Name = Check.NotNullOrWhiteSpace(name);
        _faces = Check.NotNull(faces);
    }

    /// <summary>家族名。</summary>
    public string Name { get; }

    /// <summary>家族里的字面。</summary>
    internal IReadOnlyList<FontFaceEntry> Faces => _faces;

    /// <summary>
    /// 用匹配 <paramref name="style"/> 的字面创建一个字号为 <paramref name="size"/> 的字体。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 挑选顺序：风格相符的字面优先（粗体 = OS/2 字重 &gt;= 600，或 fsSelection / macStyle 的粗体位）；
    /// 没有粗体时退回常规字面，再退回任何字面。不做合成加粗：拿到的 <see cref="Font.Style"/> 是实际字面的风格。
    /// 同一档里依次偏好正体（非斜体）、正常宽度、与目标字重（粗体 700、常规 400）最接近的字面。
    /// </para>
    /// <para>选中的字面第一次使用时才载入；载入失败（文件损坏、被删）就换下一个候选。</para>
    /// </remarks>
    /// <param name="size">字号，像素/em（即旧库以 72 dpi 计的磅值），(0, <see cref="MaxFontSize"/>]。</param>
    /// <param name="style">风格。</param>
    /// <exception cref="ArgumentOutOfRangeException">字号不在范围内（含 NaN、无穷），或风格不是定义的值。</exception>
    /// <exception cref="FontFormatException">家族里没有一个字面能载入。</exception>
    public Font CreateFont(float size, FontStyle style = FontStyle.Regular)
    {
        Check.GreaterThan(size, 0f);
        Check.LessThanOrEqual(size, MaxFontSize);
        if (!Enum.IsDefined(style))
        {
            throw new ArgumentOutOfRangeException(nameof(style), style, "Unknown font style.");
        }

        var wantBold = style == FontStyle.Bold;
        var targetWeight = wantBold ? FontFaceDescription.BoldWeight : Os2Table.NormalWeight;
        var candidates = _faces
            .Select((entry, index) => (Entry: entry, Index: index))
            .OrderBy(c => c.Entry.Description.IsBold == wantBold ? 0 : 1)
            .ThenBy(c => c.Entry.Description.IsItalic ? 1 : 0)
            .ThenBy(c => Math.Abs(c.Entry.Description.WidthClass - Os2Table.NormalWidth))
            .ThenBy(c => Math.Abs(c.Entry.Description.Weight - targetWeight))
            .ThenBy(c => c.Index);

        FontFormatException? lastError = null;
        foreach (var (entry, _) in candidates)
        {
            try
            {
                return new Font(this, entry, entry.Load(), size);
            }
            catch (FontFormatException ex)
            {
                lastError = ex;
            }
        }

        throw lastError is null
            ? new FontFormatException($"Font family '{Name}' has no faces.")
            : new FontFormatException($"No face of font family '{Name}' could be loaded: {lastError.Message}", lastError);
    }

    /// <inheritdoc />
    public override string ToString() => Name;
}
