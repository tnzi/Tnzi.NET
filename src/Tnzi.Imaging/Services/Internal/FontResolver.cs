namespace Tnzi.Imaging.Services;

/// <summary>
/// 按偏好列表挑一个装了的、能画出给定文字的字体族。
/// </summary>
/// <remarks>
/// <para>
/// 验证码与文字水印都只知道「想要哪几种字体」，不知道部署机器上装了什么：
/// Windows 有 Arial / 宋体，Linux 容器里可能只有 DejaVu 或 Noto，精简镜像里甚至一个都没有。
/// 所以顺序是：偏好列表里第一个能画出全部字符的 → 任意一个能画出全部字符的 →
/// 偏好列表里第一个装了的（字符缺字形时画成方框，总比整张验证码出不来好）→ 任意一个装了的。
/// </para>
/// <para>
/// 「能画出」按字形表判定（<see cref="Font.HasGlyph"/>），而不是按字体名猜：
/// 拉丁字体多数不含汉字，汉字验证码用它就是一排方框，而它并不报错。
/// </para>
/// </remarks>
internal static class FontResolver
{
    /// <summary>判定字形时用的字号（只看字形表，不渲染，字号无关紧要）。</summary>
    private const float ProbeSize = 12f;

    /// <summary>
    /// 挑一个字体族。
    /// </summary>
    /// <param name="preferred">偏好的字体族名，按优先级排列。</param>
    /// <param name="text">要画的文字；为空时只要求能画出 "A"。</param>
    /// <exception cref="InvalidOperationException">系统上一个可用的 TrueType 字体都没有。</exception>
    public static FontFamily Resolve(IReadOnlyList<string> preferred, string? text = null)
    {
        Check.NotNull(preferred);

        var sample = string.IsNullOrEmpty(text) ? "A" : text;
        FontFamily? firstInstalled = null;

        foreach (var name in preferred)
        {
            if (!SystemFonts.TryGet(name, out var family))
            {
                continue;
            }

            firstInstalled ??= family;
            if (CanRender(family, sample))
            {
                return family;
            }
        }

        foreach (var family in SystemFonts.Families)
        {
            firstInstalled ??= family;
            if (CanRender(family, sample))
            {
                return family;
            }
        }

        return firstInstalled
               ?? throw new InvalidOperationException("No usable TrueType fonts are installed on this machine.");
    }

    private static bool CanRender(FontFamily family, string text)
    {
        var font = family.CreateFont(ProbeSize, FontStyle.Regular);
        foreach (var rune in text.EnumerateRunes())
        {
            if (!font.HasGlyph(rune.Value))
            {
                return false;
            }
        }

        return true;
    }
}
