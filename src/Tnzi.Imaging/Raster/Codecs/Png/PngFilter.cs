namespace Tnzi.Imaging.Raster.Codecs.Png;

/// <summary>
/// 扫描行滤波（PNG 规范第 9 节，滤波方法 0 的五种滤波类型），解码与编码共用。
/// </summary>
/// <remarks>
/// 所有运算按字节取模 256。「左边」是同一行里前 <c>stride</c> 个字节（一个完整像素，不足一字节按 1），
/// 行首之前与第一行之上的字节一律按 0 算（第 9.2 节）。
/// </remarks>
internal static class PngFilter
{
    /// <summary>不滤波。</summary>
    public const byte None = 0;

    /// <summary>减去左边。</summary>
    public const byte Sub = 1;

    /// <summary>减去上边。</summary>
    public const byte Up = 2;

    /// <summary>减去左边与上边的平均值（向下取整）。</summary>
    public const byte Average = 3;

    /// <summary>减去 Paeth 预测值（第 9.4 节）。</summary>
    public const byte Paeth = 4;

    /// <summary>
    /// 就地还原一行。
    /// </summary>
    /// <param name="filterType">行首的滤波类型字节。</param>
    /// <param name="row">滤波后的一行（不含类型字节），还原结果写回这里。</param>
    /// <param name="previous">上一行已还原的字节；本行是第一行（或隔行的某一遍的第一行）时全为 0。长度与 <paramref name="row"/> 相同。</param>
    /// <param name="stride">左边相邻像素的字节距离。</param>
    /// <exception cref="InvalidImageContentException">滤波类型不是 0-4。</exception>
    public static void Unfilter(byte filterType, Span<byte> row, ReadOnlySpan<byte> previous, int stride)
    {
        switch (filterType)
        {
            case None:
                return;

            case Sub:
                for (var i = stride; i < row.Length; i++)
                {
                    row[i] = (byte)(row[i] + row[i - stride]);
                }

                return;

            case Up:
                for (var i = 0; i < row.Length; i++)
                {
                    row[i] = (byte)(row[i] + previous[i]);
                }

                return;

            case Average:
                for (var i = 0; i < Math.Min(stride, row.Length); i++)
                {
                    row[i] = (byte)(row[i] + (previous[i] >> 1));
                }

                for (var i = stride; i < row.Length; i++)
                {
                    row[i] = (byte)(row[i] + ((row[i - stride] + previous[i]) >> 1));
                }

                return;

            case Paeth:
                // 行首一个像素没有左邻与左上邻（按 0 算），Paeth 预测退化为「上」
                for (var i = 0; i < Math.Min(stride, row.Length); i++)
                {
                    row[i] = (byte)(row[i] + previous[i]);
                }

                for (var i = stride; i < row.Length; i++)
                {
                    row[i] = (byte)(row[i] + Predict(row[i - stride], previous[i], previous[i - stride]));
                }

                return;

            default:
                throw new InvalidImageContentException($"A PNG scanline uses filter type {filterType}; only 0-4 are defined.");
        }
    }

    /// <summary>
    /// 按指定类型滤波一行（编码用）。
    /// </summary>
    /// <param name="filterType">滤波类型 0-4。</param>
    /// <param name="row">原始字节。</param>
    /// <param name="previous">上一行原始字节；第一行全为 0。</param>
    /// <param name="stride">左边相邻像素的字节距离。</param>
    /// <param name="output">滤波结果，长度与 <paramref name="row"/> 相同。</param>
    public static void Apply(byte filterType, ReadOnlySpan<byte> row, ReadOnlySpan<byte> previous, int stride, Span<byte> output)
    {
        var head = Math.Min(stride, row.Length);
        switch (filterType)
        {
            case Sub:
                row[..head].CopyTo(output);
                for (var i = head; i < row.Length; i++)
                {
                    output[i] = (byte)(row[i] - row[i - stride]);
                }

                return;

            case Up:
                for (var i = 0; i < row.Length; i++)
                {
                    output[i] = (byte)(row[i] - previous[i]);
                }

                return;

            case Average:
                for (var i = 0; i < head; i++)
                {
                    output[i] = (byte)(row[i] - (previous[i] >> 1));
                }

                for (var i = head; i < row.Length; i++)
                {
                    output[i] = (byte)(row[i] - ((row[i - stride] + previous[i]) >> 1));
                }

                return;

            case Paeth:
                for (var i = 0; i < head; i++)
                {
                    output[i] = (byte)(row[i] - previous[i]);
                }

                for (var i = head; i < row.Length; i++)
                {
                    output[i] = (byte)(row[i] - Predict(row[i - stride], previous[i], previous[i - stride]));
                }

                return;

            default:
                row.CopyTo(output);
                return;
        }
    }

    /// <summary>
    /// Paeth 预测（第 9.4 节）：取左、上、左上中最接近 左 + 上 - 左上 的那一个，平局按 左、上、左上 的顺序。
    /// </summary>
    private static int Predict(byte left, byte up, byte upperLeft)
    {
        var estimate = left + up - upperLeft;
        var distanceLeft = Math.Abs(estimate - left);
        var distanceUp = Math.Abs(estimate - up);
        var distanceUpperLeft = Math.Abs(estimate - upperLeft);

        if (distanceLeft <= distanceUp && distanceLeft <= distanceUpperLeft)
        {
            return left;
        }

        return distanceUp <= distanceUpperLeft ? up : upperLeft;
    }
}
