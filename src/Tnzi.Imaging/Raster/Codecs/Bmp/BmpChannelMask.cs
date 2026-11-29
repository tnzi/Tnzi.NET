namespace Tnzi.Imaging.Raster.Codecs.Bmp;

/// <summary>
/// 16 / 32 位 BMP 一个通道的位掩码：位置、宽度与换算到 8 位的方法。
/// </summary>
/// <remarks>
/// 换算与 Chromium 一致，解出的像素与浏览器里看到的相同：
/// 不足 8 位的通道按 round(v × 255 / (2^宽度 - 1)) 放大，
/// 8 位及以上的通道取最高 8 位。
/// </remarks>
/// <param name="Mask">掩码本身（已裁到像素位数之内）。</param>
/// <param name="Shift">最低一个置位的位置。</param>
/// <param name="Bits">置位的个数；0 表示这个通道不存在。</param>
internal readonly record struct BmpChannelMask(uint Mask, int Shift, int Bits)
{
    /// <summary>8 位输出。</summary>
    private const int OutputBits = 8;

    /// <summary>这个通道是否存在（掩码非零）。</summary>
    public bool IsPresent => Bits > 0;

    /// <summary>
    /// 由文件里的掩码建一个通道。
    /// </summary>
    /// <param name="mask">掩码。</param>
    /// <param name="bitCount">每像素位数（16 或 32）。</param>
    /// <exception cref="InvalidImageContentException">掩码的置位不连续。</exception>
    /// <remarks>
    /// 超出像素位数的掩码位先裁掉（有些 V4+ 文件给 16 位像素写了 0xFF000000 的 alpha 掩码）。
    /// 不连续的掩码（例如 0b1010）没有定义好的含义，拒绝它，换算公式因此不必处理「中间有洞」的值。
    /// </remarks>
    public static BmpChannelMask Create(uint mask, int bitCount)
    {
        if (bitCount < 32)
        {
            mask &= (1u << bitCount) - 1;
        }

        if (mask == 0)
        {
            return default;
        }

        var shift = BitOperations.TrailingZeroCount(mask);
        var run = (ulong)(mask >> shift);
        if ((run & (run + 1)) != 0)
        {
            throw new InvalidImageContentException($"The BMP channel mask 0x{mask:X8} is not one contiguous run of bits.");
        }

        return new BmpChannelMask(mask, shift, BitOperations.PopCount(mask));
    }

    /// <summary>
    /// 从一个像素值里取出这个通道，换算到 8 位。通道不存在时返回 0。
    /// </summary>
    public byte Extract(uint pixel)
    {
        if (Bits == 0)
        {
            return 0;
        }

        var value = (pixel & Mask) >> Shift;
        if (Bits >= OutputBits)
        {
            return (byte)(value >> (Bits - OutputBits));
        }

        var max = (1u << Bits) - 1;
        return (byte)(((value * 255) + (max / 2)) / max);
    }
}
