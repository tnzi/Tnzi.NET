namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// WebP 容器用到的 FourCC（四个 ASCII 字符按小端读成 32 位整数，RFC 9649 第 2.2 节）。
/// </summary>
internal static class WebPFourCC
{
    /// <summary><c>RIFF</c>。</summary>
    public const uint Riff = 0x46464952;

    /// <summary><c>WEBP</c>（RIFF 形式类型）。</summary>
    public const uint WebP = 0x50424557;

    /// <summary><c>VP8 </c>：有损码流。</summary>
    public const uint Vp8 = 0x20385056;

    /// <summary><c>VP8L</c>：无损码流。</summary>
    public const uint Vp8L = 0x4C385056;

    /// <summary><c>VP8X</c>：扩展格式头。</summary>
    public const uint Vp8X = 0x58385056;

    /// <summary><c>ALPH</c>：有损帧的 alpha 平面。</summary>
    public const uint Alpha = 0x48504C41;

    /// <summary><c>ANMF</c>：动画的一帧。</summary>
    public const uint AnimationFrame = 0x464D4E41;

    /// <summary>把 FourCC 还原成四个字符（写进异常信息）。</summary>
    public static string ToText(uint fourCC)
    {
        Span<char> text = stackalloc char[4];
        for (var i = 0; i < 4; i++)
        {
            var c = (char)((fourCC >> (i * 8)) & 0xFF);
            text[i] = c is >= ' ' and <= '~' ? c : '?';
        }

        return new string(text);
    }
}
