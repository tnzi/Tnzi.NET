namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// 撤销水平差分预测（Predictor = 2，TIFF 6.0 第 14 节）：每个样本存的是它与同一行里左边那个像素同一样本的差。
/// </summary>
/// <remarks>
/// 按样本宽度做模 2^位深 的加法；16 位样本按文件的字节序读写。
/// 只遍历解压缓冲区本身，下标全部由已校验的行字节数推出。
/// </remarks>
internal static class TiffPredictor
{
    /// <summary>
    /// 原地撤销一整个条带 / 分块的预测。
    /// </summary>
    /// <param name="buffer">解压后的数据，<paramref name="rows"/> × <paramref name="rowBytes"/> 字节。</param>
    /// <param name="rows">行数。</param>
    /// <param name="rowBytes">每行字节数。</param>
    /// <param name="samplesPerRow">每行的样本数（行宽 × 每像素样本数）。</param>
    /// <param name="samplesPerPixel">每像素样本数（差分的步长）。</param>
    /// <param name="bitsPerSample">8 或 16。</param>
    /// <param name="order">16 位样本的字节序。</param>
    public static void Undo(Span<byte> buffer, int rows, int rowBytes, int samplesPerRow, int samplesPerPixel, int bitsPerSample, TiffByteOrder order)
    {
        for (var y = 0; y < rows; y++)
        {
            var row = buffer.Slice(y * rowBytes, rowBytes);
            if (bitsPerSample == 8)
            {
                Undo8(row[..samplesPerRow], samplesPerPixel);
            }
            else
            {
                Undo16(row[..(samplesPerRow * 2)], samplesPerPixel, order);
            }
        }
    }

    private static void Undo8(Span<byte> row, int stride)
    {
        for (var i = stride; i < row.Length; i++)
        {
            row[i] = (byte)(row[i] + row[i - stride]);
        }
    }

    private static void Undo16(Span<byte> row, int stride, TiffByteOrder order)
    {
        var samples = row.Length / 2;
        var step = stride * 2;
        for (var i = stride; i < samples; i++)
        {
            var at = i * 2;
            var sum = (ushort)(order.UInt16(row, at) + order.UInt16(row, at - step));
            if (order.BigEndian)
            {
                BinaryPrimitives.WriteUInt16BigEndian(row.Slice(at, 2), sum);
            }
            else
            {
                BinaryPrimitives.WriteUInt16LittleEndian(row.Slice(at, 2), sum);
            }
        }
    }
}
