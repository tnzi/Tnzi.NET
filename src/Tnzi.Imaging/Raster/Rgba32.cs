namespace Tnzi.Imaging.Raster;

/// <summary>
/// 一个 RGBA 像素（每通道 8 位，非预乘 alpha），同时也是本包里所有 API 使用的颜色类型。
/// </summary>
/// <remarks>
/// <para>
/// 像素与颜色用同一个类型：本包只处理 8 位 sRGB 的位图，没有第二种颜色空间或位深，
/// 分成两个类型只会多出一层没有信息量的换算。
/// </para>
/// <para>
/// <c>default(Rgba32)</c> 是全透明的黑色，新建的 <see cref="RasterImage"/> 就是这个底色。
/// 内存布局固定为 R、G、B、A 四个字节，编解码器按这个顺序读写。
/// </para>
/// </remarks>
/// <param name="R">红色通道。</param>
/// <param name="G">绿色通道。</param>
/// <param name="B">蓝色通道。</param>
/// <param name="A">alpha 通道，255 为完全不透明。</param>
[StructLayout(LayoutKind.Sequential)]
[ExperimentalApi(Reason = "The in-house raster engine is new; its surface may still grow and change as formats and operations are added")]
public readonly record struct Rgba32(byte R, byte G, byte B, byte A)
{
    /// <summary>不透明黑色。</summary>
    public static readonly Rgba32 Black = new(0, 0, 0);

    /// <summary>不透明白色。</summary>
    public static readonly Rgba32 White = new(255, 255, 255);

    /// <summary>不透明银灰色（192, 192, 192）。</summary>
    public static readonly Rgba32 Silver = new(192, 192, 192);

    /// <summary>全透明（黑色、alpha 为 0）。</summary>
    public static readonly Rgba32 Transparent = default;

    /// <summary>
    /// 不透明颜色。
    /// </summary>
    /// <param name="r">红色通道。</param>
    /// <param name="g">绿色通道。</param>
    /// <param name="b">蓝色通道。</param>
    public Rgba32(byte r, byte g, byte b)
        : this(r, g, b, 255)
    {
    }

    /// <summary>
    /// 换一个 alpha，颜色通道不变。
    /// </summary>
    /// <param name="alpha">不透明度，0 为全透明、1 为完全不透明；超出范围的值夹到边界。</param>
    /// <returns>新的颜色。</returns>
    public Rgba32 WithAlpha(float alpha)
    {
        var clamped = float.IsNaN(alpha) ? 0f : Math.Clamp(alpha, 0f, 1f);
        return this with { A = (byte)MathF.Round(clamped * 255f) };
    }

    /// <summary>
    /// 解析十六进制颜色。
    /// </summary>
    /// <param name="hex">
    /// <c>RGB</c>、<c>RGBA</c>、<c>RRGGBB</c> 或 <c>RRGGBBAA</c>，可带前导 <c>#</c>。
    /// 省略 alpha 时为完全不透明。
    /// </param>
    /// <param name="color">解析结果；失败时为 <see cref="Transparent"/>。</param>
    /// <returns>是否解析成功。</returns>
    public static bool TryParseHex(string? hex, out Rgba32 color)
    {
        color = Transparent;
        if (string.IsNullOrWhiteSpace(hex))
        {
            return false;
        }

        var digits = hex.AsSpan().Trim();
        if (digits.Length > 0 && digits[0] == '#')
        {
            digits = digits[1..];
        }

        Span<byte> channels = stackalloc byte[4];
        channels[3] = 255;

        switch (digits.Length)
        {
            case 3:
            case 4:
                for (var i = 0; i < digits.Length; i++)
                {
                    if (!TryParseNibble(digits[i], out var nibble))
                    {
                        return false;
                    }

                    channels[i] = (byte)(nibble * 17);
                }

                break;

            case 6:
            case 8:
                for (var i = 0; i < digits.Length / 2; i++)
                {
                    if (!TryParseNibble(digits[i * 2], out var high) || !TryParseNibble(digits[(i * 2) + 1], out var low))
                    {
                        return false;
                    }

                    channels[i] = (byte)((high << 4) | low);
                }

                break;

            default:
                return false;
        }

        color = new Rgba32(channels[0], channels[1], channels[2], channels[3]);
        return true;
    }

    /// <summary>
    /// 转成 <c>#RRGGBBAA</c> 形式的十六进制字符串。
    /// </summary>
    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}{A:X2}";

    private static bool TryParseNibble(char c, out int value)
    {
        value = c switch
        {
            >= '0' and <= '9' => c - '0',
            >= 'a' and <= 'f' => c - 'a' + 10,
            >= 'A' and <= 'F' => c - 'A' + 10,
            _ => -1
        };

        return value >= 0;
    }
}
