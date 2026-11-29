namespace Tnzi.Imaging.Raster;

/// <summary>
/// 源覆盖（source-over）混合，按非预乘的 8 位颜色算。
/// </summary>
/// <remarks>
/// <para>
/// 源的有效不透明度 sa = 源 alpha × 系数（系数 = 覆盖率 × 整体不透明度），目标 da = 目标 alpha：
/// 结果 alpha = sa + da·(1 - sa)，结果颜色 = (源色·sa + 目标色·da·(1 - sa)) / 结果 alpha，四舍五入。
/// 颜色要除以结果 alpha，否则半透明的底上画半透明的色会越画越暗。
/// </para>
/// <para>
/// 两个精确性的保证：sa = 1（不透明的源、满覆盖）时结果就是源本身；同一个颜色画在自己上面颜色不变。
/// </para>
/// </remarks>
internal static class PixelBlender
{
    private const float MaxChannel = 255f;

    /// <summary>
    /// 把 <paramref name="source"/> 以 <paramref name="factor"/>（0..1）的强度盖到 <paramref name="destination"/> 上。
    /// </summary>
    public static Rgba32 SourceOver(Rgba32 destination, Rgba32 source, float factor)
    {
        var sourceAlpha = source.A * factor * (1f / MaxChannel);
        if (!(sourceAlpha > 0f))
        {
            return destination;
        }

        if (sourceAlpha >= 1f)
        {
            return source;
        }

        var destinationWeight = destination.A * (1f / MaxChannel) * (1f - sourceAlpha);
        var alpha = sourceAlpha + destinationWeight;
        var outputAlpha = ToChannel(alpha * MaxChannel);
        if (outputAlpha == 0)
        {
            // 只有目标本来就全透明、源又淡到取整为 0 时才会到这里：什么都看不见，保留目标。
            return destination;
        }

        var inverse = 1f / alpha;
        return new Rgba32(
            ToChannel(((source.R * sourceAlpha) + (destination.R * destinationWeight)) * inverse),
            ToChannel(((source.G * sourceAlpha) + (destination.G * destinationWeight)) * inverse),
            ToChannel(((source.B * sourceAlpha) + (destination.B * destinationWeight)) * inverse),
            outputAlpha);
    }

    /// <summary>四舍五入并夹到 0..255。</summary>
    private static byte ToChannel(float value)
    {
        if (!(value > 0f))
        {
            return 0;
        }

        return value >= MaxChannel ? (byte)255 : (byte)(value + 0.5f);
    }
}
