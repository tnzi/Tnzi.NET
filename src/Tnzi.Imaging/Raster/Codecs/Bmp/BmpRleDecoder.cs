namespace Tnzi.Imaging.Raster.Codecs.Bmp;

/// <summary>
/// BI_RLE8 / BI_RLE4 的游程解码（Windows GDI「Bitmap Compression」）。
/// </summary>
/// <remarks>
/// <para>
/// 数据是一串两字节的指令：<c>n, v</c>（n &gt; 0）是 n 个像素的游程（RLE4 里高低两个半字节交替）；
/// <c>0, 0</c> 行尾，<c>0, 1</c> 图尾，<c>0, 2, dx, dy</c> 光标右移 dx、上移 dy 行，
/// <c>0, n</c>（n ≥ 3）是 n 个字面像素，补齐到偶数字节。
/// </para>
/// <para>
/// 这类格式的历史漏洞全是「光标被指令带出了图像」：位移跳到图外、游程越过行尾、字面串长于剩余数据。
/// 这里光标的每一次写都先与宽高比较：越过行尾的像素丢弃（不折行），跳到最后一行之上就结束，
/// 字面串读到数据末尾就停。从未写到的像素保持调用方给的底色（不透明黑色，与 Chromium 一致）。
/// 每条指令至少消耗两个字节，每次写的像素数不超过剩余行宽，所以总工作量与输入长度加像素数成正比。
/// </para>
/// </remarks>
internal static class BmpRleDecoder
{
    /// <summary>转义字节（第一个字节为 0 时第二个字节的含义）：行尾。</summary>
    private const byte EndOfLine = 0;

    /// <summary>转义：图尾。</summary>
    private const byte EndOfBitmap = 1;

    /// <summary>转义：位移。</summary>
    private const byte Delta = 2;

    /// <summary>
    /// 解码到像素缓冲区（自下而上存储：第 0 行是图像最底下一行）。
    /// </summary>
    /// <param name="source">像素数据（从像素偏移到文件末尾）。</param>
    /// <param name="width">宽度。</param>
    /// <param name="height">高度。</param>
    /// <param name="palette">256 项的调色板（越界索引已是黑色）。</param>
    /// <param name="fourBit">是否 RLE4。</param>
    /// <param name="pixels">输出，按显示顺序（自上而下）排列，已填好底色。</param>
    /// <param name="cancellationToken">取消令牌，每换一行检查一次。</param>
    public static void Decode(ReadOnlySpan<byte> source, int width, int height, Rgba32[] palette, bool fourBit, Rgba32[] pixels, CancellationToken cancellationToken)
    {
        var x = 0;
        var y = 0;
        var position = 0;

        while (position + 1 < source.Length && y < height)
        {
            int count = source[position];
            var value = source[position + 1];
            position += 2;

            if (count > 0)
            {
                var row = pixels.AsSpan((height - 1 - y) * width, width);
                var end = Math.Min(x + count, width);
                for (var i = x; i < end; i++)
                {
                    var run = i - x;
                    row[i] = palette[fourBit ? ((run & 1) == 0 ? value >> 4 : value & 0x0F) : value];
                }

                x = end;
                continue;
            }

            switch (value)
            {
                case EndOfLine:
                    x = 0;
                    y++;
                    cancellationToken.ThrowIfCancellationRequested();
                    break;

                case EndOfBitmap:
                    return;

                case Delta:
                    if (position + 1 >= source.Length)
                    {
                        return;
                    }

                    x = Math.Min(x + source[position], width);
                    y += source[position + 1];
                    position += 2;
                    cancellationToken.ThrowIfCancellationRequested();
                    break;

                default:
                    position = CopyLiteral(source, position, value, fourBit, palette, pixels.AsSpan((height - 1 - y) * width, width), ref x);
                    break;
            }
        }
    }

    /// <summary>
    /// 字面串：<paramref name="count"/> 个像素，数据补齐到偶数字节；越过行尾的丢弃，数据不够时写到哪算哪。
    /// </summary>
    /// <returns>字面串之后的数据位置（不超过数据长度）。</returns>
    private static int CopyLiteral(ReadOnlySpan<byte> source, int position, int count, bool fourBit, Rgba32[] palette, Span<Rgba32> row, ref int x)
    {
        var dataBytes = fourBit ? (count + 1) / 2 : count;
        var available = Math.Min(dataBytes, source.Length - position);
        var literal = source.Slice(position, available);
        var pixelsAvailable = fourBit ? Math.Min(count, available * 2) : available;

        var end = Math.Min(x + pixelsAvailable, row.Length);
        for (var i = x; i < end; i++)
        {
            var n = i - x;
            row[i] = palette[fourBit ? ((n & 1) == 0 ? literal[n >> 1] >> 4 : literal[n >> 1] & 0x0F) : literal[n]];
        }

        x = Math.Min(x + count, row.Length);
        var padded = (dataBytes + 1) & ~1;
        return (int)Math.Min((long)position + padded, source.Length);
    }
}
