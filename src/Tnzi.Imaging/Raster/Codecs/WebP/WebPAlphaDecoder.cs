namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// <c>ALPH</c> 块解码（RFC 9649 第 2.7.1.2 节）：有损帧的 alpha 平面，原样存放或以无头的 VP8L 流压缩（取绿色通道），
/// 再按四种滤波之一还原。
/// </summary>
/// <remarks>
/// 平面尺寸不在块里，由帧尺寸给出（调用方已经做过像素上限检查）。原样存放时数据不足一整个平面就是损坏，
/// 不会把缺的部分补零：那会让一个截断的文件解出一张大半透明的图，而不是报错。
/// 预处理字段（P）只是给显示端的提示，解码时忽略；保留位同样忽略（规范要求读者忽略它们）。
/// </remarks>
internal static class WebPAlphaDecoder
{
    private const int CompressionMask = 0x03;
    private const int FilterShift = 2;
    private const int FilterMask = 0x03;
    private const int NoCompression = 0;
    private const int LosslessCompression = 1;
    private const int HorizontalFilter = 1;
    private const int VerticalFilter = 2;
    private const int GradientFilter = 3;

    /// <summary>
    /// 解出一帧的 alpha 平面（按行，每像素一字节）。
    /// </summary>
    /// <param name="chunk"><c>ALPH</c> 块的内容（含首字节的标志）。</param>
    /// <param name="width">帧宽度。</param>
    /// <param name="height">帧高度。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <exception cref="InvalidImageContentException">块为空、压缩方式未知、平面太短或压缩流损坏。</exception>
    public static byte[] Decode(ReadOnlySpan<byte> chunk, int width, int height, CancellationToken cancellationToken)
    {
        if (chunk.IsEmpty)
        {
            throw new InvalidImageContentException("The WebP alpha chunk is empty.");
        }

        var compression = chunk[0] & CompressionMask;
        var filter = (chunk[0] >> FilterShift) & FilterMask;
        var data = chunk[1..];
        var size = width * height;

        byte[] alpha;
        switch (compression)
        {
            case NoCompression:
                if (data.Length < size)
                {
                    throw new InvalidImageContentException($"The WebP alpha plane holds {data.Length} bytes but a {width}x{height} frame needs {size}.");
                }

                alpha = data[..size].ToArray();
                break;

            case LosslessCompression:
            {
                var reader = new Vp8LBitReader(data);
                var argb = Vp8LDecoder.DecodeImageStream(ref reader, width, height, cancellationToken);
                alpha = new byte[size];
                for (var i = 0; i < size; i++)
                {
                    alpha[i] = (byte)(argb[i] >> 8);
                }

                break;
            }

            default:
                throw new InvalidImageContentException($"The WebP alpha chunk uses unknown compression method {compression}.");
        }

        Unfilter(alpha, width, height, filter, cancellationToken);
        return alpha;
    }

    /// <summary>
    /// 还原滤波：alpha = (预测值 + 存储值) mod 256。左上角预测值为 0；首行一律取左邻，
    /// 水平与梯度滤波的首列取上邻（规范 Figure 11 之后的边界规则）。
    /// </summary>
    private static void Unfilter(byte[] alpha, int width, int height, int filter, CancellationToken cancellationToken)
    {
        if (filter == 0)
        {
            return;
        }

        for (var x = 1; x < width; x++)
        {
            alpha[x] += alpha[x - 1];
        }

        for (var y = 1; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = y * width;
            var above = row - width;
            alpha[row] += alpha[above];

            for (var x = 1; x < width; x++)
            {
                var index = row + x;
                var predictor = filter switch
                {
                    HorizontalFilter => alpha[index - 1],
                    VerticalFilter => alpha[above + x],
                    GradientFilter => Math.Clamp(alpha[index - 1] + alpha[above + x] - alpha[above + x - 1], 0, 255),
                    _ => 0,
                };

                alpha[index] = (byte)(alpha[index] + predictor);
            }
        }
    }
}
