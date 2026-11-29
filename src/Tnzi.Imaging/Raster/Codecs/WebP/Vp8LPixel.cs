namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// VP8L 内部的 ARGB 像素运算（<c>0xAARRGGBB</c>，每通道 8 位，通道之间互不进位）。
/// </summary>
internal static class Vp8LPixel
{
    /// <summary>不透明黑色，预测模式 0 与左上角像素的预测值（RFC 9649 第 3.5.1 节）。</summary>
    public const uint OpaqueBlack = 0xFF000000u;

    /// <summary>颜色缓存的乘法哈希常数（RFC 9649 第 3.6.2.3 节）。</summary>
    public const uint ColorCacheMultiplier = 0x1E35A7BDu;

    /// <summary>逐通道相加、各自取模 256。</summary>
    public static uint Add(uint a, uint b)
    {
        var alphaGreen = (a & 0xFF00FF00u) + (b & 0xFF00FF00u);
        var redBlue = (a & 0x00FF00FFu) + (b & 0x00FF00FFu);
        return (alphaGreen & 0xFF00FF00u) | (redBlue & 0x00FF00FFu);
    }

    /// <summary>逐通道相减、各自取模 256。</summary>
    public static uint Subtract(uint a, uint b)
    {
        var alphaGreen = 0x00FF00FFu + (a & 0xFF00FF00u) - (b & 0xFF00FF00u);
        var redBlue = 0xFF00FF00u + (a & 0x00FF00FFu) - (b & 0x00FF00FFu);
        return (alphaGreen & 0xFF00FF00u) | (redBlue & 0x00FF00FFu);
    }

    /// <summary>颜色缓存下标：<c>(0x1e35a7bd × 颜色) &gt;&gt; (32 - 位数)</c>。</summary>
    public static int CacheIndex(uint argb, int shift) => (int)((argb * ColorCacheMultiplier) >> shift);

    /// <summary>转成本包的 <see cref="Rgba32"/>。</summary>
    public static Rgba32 ToRgba(uint argb) => new((byte)(argb >> 16), (byte)(argb >> 8), (byte)argb, (byte)(argb >> 24));

    /// <summary>由 <see cref="Rgba32"/> 转成 ARGB。</summary>
    public static uint FromRgba(Rgba32 pixel) => ((uint)pixel.A << 24) | ((uint)pixel.R << 16) | ((uint)pixel.G << 8) | pixel.B;
}
