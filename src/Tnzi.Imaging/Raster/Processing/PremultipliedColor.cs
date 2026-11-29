namespace Tnzi.Imaging.Raster;

/// <summary>
/// 8 位非预乘像素与预乘浮点值（颜色分量乘以 alpha / 255，仍在 0..255 的尺度上）之间的换算。
/// </summary>
/// <remarks>
/// 缩放、模糊都在预乘空间里做加权和：直接对非预乘的 RGBA 求和，全透明像素里那个看不见的颜色
/// 会按它的权重混进相邻的不透明像素，透明区域的边缘出现一圈脏边。预乘后透明像素的颜色分量都是 0。
/// </remarks>
internal static class PremultipliedColor
{
    /// <summary>8 位通道的最大值。</summary>
    private const float MaxChannel = 255f;

    /// <summary>8 位非预乘像素 → 预乘浮点。</summary>
    public static Vector4 Premultiply(Rgba32 pixel)
    {
        var alpha = pixel.A * (1f / MaxChannel);
        return new Vector4(pixel.R * alpha, pixel.G * alpha, pixel.B * alpha, pixel.A);
    }

    /// <summary>
    /// 预乘浮点 → 8 位非预乘像素：先定 alpha，再把颜色除回去；取整后夹到 0..255。
    /// </summary>
    /// <remarks>
    /// Catmull-Rom 的负瓣会让结果略微越过 0 或 255，预乘颜色也可能略大于 alpha，所以颜色与 alpha 都要夹。
    /// alpha 取整为 0 的像素整个是透明的，颜色没有意义，统一给全透明的黑色。
    /// </remarks>
    public static Rgba32 ToPixel(Vector4 value)
    {
        var alpha = ToChannel(value.W);
        if (alpha == 0)
        {
            return default;
        }

        var scale = MaxChannel / value.W;
        return new Rgba32(ToChannel(value.X * scale), ToChannel(value.Y * scale), ToChannel(value.Z * scale), alpha);
    }

    /// <summary>四舍五入并夹到 0..255；NaN 当 0。</summary>
    private static byte ToChannel(float value)
    {
        if (!(value > 0f))
        {
            return 0;
        }

        return value >= MaxChannel ? (byte)255 : (byte)(value + 0.5f);
    }
}
