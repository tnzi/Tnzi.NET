namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// 把解压缓冲区里的一行拆成一个个样本值（原始位深，1、2、4 位按高位在前打包，16 位按文件字节序）。
/// </summary>
/// <remarks>
/// 交错存储时一行就是全部样本依次排列（步长 1）；分平面存储时每个平面的一行只有一个样本，
/// 按步长 SamplesPerPixel 写进同一个样本行里，之后的颜色换算不必区分两种存储方式。
/// 读的范围由样本数与位深算出，不超过行字节数（<see cref="TiffImageLayout.SegmentRowBytes"/>）。
/// </remarks>
internal static class TiffSampleUnpacker
{
    /// <summary>
    /// 拆出 <paramref name="count"/> 个样本。
    /// </summary>
    /// <param name="row">解压缓冲区里的一行。</param>
    /// <param name="bitsPerSample">位深。</param>
    /// <param name="order">16 位样本的字节序。</param>
    /// <param name="count">样本个数。</param>
    /// <param name="destination">样本行。</param>
    /// <param name="start">第一个样本写到的位置。</param>
    /// <param name="stride">相邻样本在 <paramref name="destination"/> 里的间隔。</param>
    public static void Unpack(ReadOnlySpan<byte> row, int bitsPerSample, TiffByteOrder order, int count, Span<ushort> destination, int start, int stride)
    {
        switch (bitsPerSample)
        {
            case 8:
                Unpack8(row[..count], destination, start, stride);
                break;

            case 16:
                Unpack16(row[..(count * 2)], order, destination, start, stride);
                break;

            default:
                UnpackBits(row, bitsPerSample, count, destination, start, stride);
                break;
        }
    }

    private static void Unpack8(ReadOnlySpan<byte> row, Span<ushort> destination, int start, int stride)
    {
        if (stride == 1)
        {
            var target = destination.Slice(start, row.Length);
            for (var i = 0; i < row.Length; i++)
            {
                target[i] = row[i];
            }

            return;
        }

        for (var i = 0; i < row.Length; i++)
        {
            destination[start + (i * stride)] = row[i];
        }
    }

    private static void Unpack16(ReadOnlySpan<byte> row, TiffByteOrder order, Span<ushort> destination, int start, int stride)
    {
        var count = row.Length / 2;
        for (var i = 0; i < count; i++)
        {
            destination[start + (i * stride)] = order.UInt16(row, i * 2);
        }
    }

    private static void UnpackBits(ReadOnlySpan<byte> row, int bitsPerSample, int count, Span<ushort> destination, int start, int stride)
    {
        var mask = (1 << bitsPerSample) - 1;
        for (var i = 0; i < count; i++)
        {
            var bit = i * bitsPerSample;
            var shift = 8 - bitsPerSample - (bit & 7);
            destination[start + (i * stride)] = (ushort)((row[bit >> 3] >> shift) & mask);
        }
    }
}
