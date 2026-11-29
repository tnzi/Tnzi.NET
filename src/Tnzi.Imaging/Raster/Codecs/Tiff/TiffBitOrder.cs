namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// FillOrder = 2 的处理：把每个字节按位反转成高位在前。
/// </summary>
/// <remarks>
/// libtiff 对 FillOrder = 2 的文件是在解压<b>之前</b>反转原始（压缩后的）字节，写入时则在压缩之后反转；
/// 传真解码器自己按反转后的位序读，效果相同。这里照同一口径对所有压缩方式先反转输入。
/// </remarks>
internal static class TiffBitOrder
{
    private static readonly byte[] Reversed = BuildTable();

    /// <summary>把 <paramref name="source"/> 的每个字节反转后写进 <paramref name="destination"/>（长度相同）。</summary>
    public static void Reverse(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        var table = Reversed;
        for (var i = 0; i < source.Length; i++)
        {
            destination[i] = table[source[i]];
        }
    }

    private static byte[] BuildTable()
    {
        var table = new byte[256];
        for (var value = 0; value < 256; value++)
        {
            var reversed = 0;
            for (var bit = 0; bit < 8; bit++)
            {
                if ((value & (1 << bit)) != 0)
                {
                    reversed |= 0x80 >> bit;
                }
            }

            table[value] = (byte)reversed;
        }

        return table;
    }
}
