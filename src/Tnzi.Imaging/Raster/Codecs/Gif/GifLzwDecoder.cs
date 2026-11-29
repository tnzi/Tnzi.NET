namespace Tnzi.Imaging.Raster.Codecs.Gif;

/// <summary>
/// GIF 的变长 LZW 解码（GIF89a 规范附录 F）。
/// </summary>
/// <remarks>
/// <para>
/// 码表最多 4096 项（12 位码）。表满之后不再加项、码长停在 12 位，直到出现清除码（「延迟清除」，很多编码器这样写）。
/// 一个码等于下一个待分配的码时是 KwKwK 情形：它代表「上一个串 + 上一个串的首字节」。
/// </para>
/// <para>
/// 对恶意输入的口径：大于下一个待分配码的码、清除码之后紧跟的非字面码，都意味着数据已经不可信，解码就此停下；
/// 数据在结束码之前用完、或者整条流从不发清除码与结束码，同样在数据用完处停下。没写到的像素保持透明，这与浏览器显示残缺 GIF 的方式一致。
/// </para>
/// <para>
/// 码表里每个串的前缀码都小于它自己，展开一个串的步数因此不超过 4096，用一块 4096 字节的缓冲区就放得下。
/// 解出的像素数以帧的宽 × 高为上限，帧尺寸在调用前已经过像素上限检查。
/// </para>
/// </remarks>
internal static class GifLzwDecoder
{
    /// <summary>码表容量：12 位码（附录 F）。</summary>
    private const int MaxCodes = 4096;

    /// <summary>最大码长。</summary>
    private const int MaxCodeSize = 12;

    /// <summary>
    /// 解码一帧的 LZW 数据，逐行交给 <paramref name="writer"/>。
    /// </summary>
    /// <param name="data">整份文件。</param>
    /// <param name="position">数据子块链的起点。</param>
    /// <param name="minimumCodeSize">最小码长 2-8（调用方已校验）。</param>
    /// <param name="width">帧宽，至少 1。</param>
    /// <param name="height">帧高，至少 1。</param>
    /// <param name="writer">行的去处。</param>
    /// <param name="cancellationToken">取消令牌，每行检查一次。</param>
    public static void Decode(ReadOnlySpan<byte> data, int position, int minimumCodeSize, int width, int height, GifFrameWriter writer, CancellationToken cancellationToken)
    {
        var prefix = new short[MaxCodes];
        var suffix = new byte[MaxCodes];
        var first = new byte[MaxCodes];
        var length = new short[MaxCodes];
        var expanded = new byte[MaxCodes];
        var row = new byte[width];

        var clear = 1 << minimumCodeSize;
        var end = clear + 1;
        for (var i = 0; i < clear; i++)
        {
            suffix[i] = (byte)i;
            first[i] = (byte)i;
            length[i] = 1;
        }

        var next = end + 1;
        var codeSize = minimumCodeSize + 1;
        var previous = -1;
        var rowFill = 0;
        var rowIndex = 0;
        var reader = new GifCodeReader(data, position);

        while (rowIndex < height && reader.TryRead(codeSize, out var code))
        {
            if (code == clear)
            {
                next = end + 1;
                codeSize = minimumCodeSize + 1;
                previous = -1;
                continue;
            }

            if (code == end)
            {
                break;
            }

            if (previous < 0)
            {
                if (code > end)
                {
                    break;
                }

                previous = code;
            }
            else
            {
                if (code > next)
                {
                    break;
                }

                if (next < MaxCodes)
                {
                    prefix[next] = (short)previous;
                    suffix[next] = code < next ? first[code] : first[previous];
                    first[next] = first[previous];
                    length[next] = (short)(length[previous] + 1);
                    next++;
                    if (next == 1 << codeSize && codeSize < MaxCodeSize)
                    {
                        codeSize++;
                    }
                }

                previous = code;
            }

            // 展开这个码代表的串（从尾往头沿前缀链走），再按行切给写入方
            var count = length[code];
            for (int i = count - 1, c = code; i >= 0; i--, c = prefix[c])
            {
                expanded[i] = suffix[c];
            }

            var produced = expanded.AsSpan(0, count);
            while (!produced.IsEmpty && rowIndex < height)
            {
                var take = Math.Min(produced.Length, width - rowFill);
                produced[..take].CopyTo(row.AsSpan(rowFill));
                produced = produced[take..];
                rowFill += take;
                if (rowFill == width)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    writer.WriteRow(rowIndex++, row);
                    rowFill = 0;
                }
            }
        }

        if (rowFill > 0 && rowIndex < height)
        {
            writer.WriteRow(rowIndex, row.AsSpan(0, rowFill));
        }
    }
}
