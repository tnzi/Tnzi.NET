namespace Tnzi.Imaging.Raster;

/// <summary>
/// 整数倍的块平均缩小：每 fx × fy 个源像素（在预乘空间里）平均成一个像素。极端缩小的第一步。
/// </summary>
/// <remarks>
/// <para>
/// Catmull-Rom 缩小 n 倍时每个输出像素的窗口约 4n 个源像素，n 来自调用方给的尺寸（一张 1×4000 万的图缩到 1×1，
/// 窗口就是 4000 万行）。先用块平均把倍数降到 <see cref="CatmullRomAxis.MaxScale"/> 以内，再做 Catmull-Rom，
/// 窗口、权重缓冲与环形缓冲就都是有界的常数大小。这与常见图像库「先整数缩小、再用核精缩」的做法一致；
/// 块平均本身是一个盒式低通，比 Catmull-Rom 的核窄得多（倍数至少还剩 8），对结果的影响只是略多一点柔化。
/// </para>
/// <para>
/// 最后一列 / 一行的块可能不满，按实际包含的像素平均。开销与源像素数成正比，额外内存是缩小后的那张图。
/// 块可以很大（1×4000 万缩到 1×1 时一块是 50 万行），所以累加用 double：单精度加到几千万就丢掉了个位。
/// </para>
/// </remarks>
internal static class BoxShrink
{
    /// <summary>块平均之后留给 Catmull-Rom 的最小倍数：块宽 = floor(倍数 / 8)，剩下的倍数落在 [8, 16) 附近。</summary>
    private const double ResidualScale = 8d;

    /// <summary>每像素的通道数（预乘的 R、G、B、A）。</summary>
    private const int Channels = 4;

    /// <summary>
    /// 把 <paramref name="sourceLength"/> 缩到 <paramref name="outputLength"/> 时先做的块平均宽度；不需要时为 1。
    /// </summary>
    public static int Factor(int sourceLength, int outputLength)
    {
        var scale = (double)sourceLength / outputLength;
        return scale > CatmullRomAxis.MaxScale ? (int)Math.Floor(scale / ResidualScale) : 1;
    }

    /// <summary>
    /// 块平均缩小。
    /// </summary>
    /// <param name="source">源图。</param>
    /// <param name="factorX">横向块宽，至少 1。</param>
    /// <param name="factorY">纵向块高，至少 1。</param>
    /// <param name="cancellationToken">每个输出行检查一次。</param>
    /// <returns>ceil(宽 / fx) × ceil(高 / fy) 的新图。</returns>
    public static RasterImage Apply(RasterImage source, int factorX, int factorY, CancellationToken cancellationToken)
    {
        var width = (int)(((long)source.Width + factorX - 1) / factorX);
        var height = (int)(((long)source.Height + factorY - 1) / factorY);
        var destination = new RasterImage(width, height);
        var sums = new double[width * Channels];

        for (var outputY = 0; outputY < height; outputY++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var firstRow = outputY * factorY;
            var rows = Math.Min(factorY, source.Height - firstRow);
            sums.AsSpan().Clear();

            for (var y = firstRow; y < firstRow + rows; y++)
            {
                AccumulateRow(source.GetRowSpan(y), factorX, sums);
            }

            var target = destination.GetRowSpan(outputY);
            for (var outputX = 0; outputX < width; outputX++)
            {
                var columns = Math.Min(factorX, source.Width - (outputX * factorX));
                var count = (double)columns * rows;
                var sum = sums.AsSpan(outputX * Channels, Channels);
                target[outputX] = PremultipliedColor.ToPixel(new Vector4((float)(sum[0] / count), (float)(sum[1] / count), (float)(sum[2] / count), (float)(sum[3] / count)));
            }
        }

        return destination;
    }

    /// <summary>把一个源行按块宽累加进每个输出列。</summary>
    private static void AccumulateRow(ReadOnlySpan<Rgba32> row, int factorX, double[] sums)
    {
        for (var outputX = 0; outputX < sums.Length / Channels; outputX++)
        {
            var block = row.Slice(outputX * factorX, Math.Min(factorX, row.Length - (outputX * factorX)));
            var sum = sums.AsSpan(outputX * Channels, Channels);
            foreach (var pixel in block)
            {
                var value = PremultipliedColor.Premultiply(pixel);
                sum[0] += value.X;
                sum[1] += value.Y;
                sum[2] += value.Z;
                sum[3] += value.W;
            }
        }
    }
}
