namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// PackBits 解压（TIFF 6.0 第 9 节）。
/// </summary>
/// <remarks>
/// 控制字节 n：0..127 照抄后面 n + 1 个字节，-127..-1 把下一个字节重复 1 - n 次，-128 什么也不做。
/// 输出写满即停，多余的数据丢弃（与 libtiff 的处理一致）：一个声明「重复 128 次」的控制字节
/// 落在缓冲区末尾时，只写到缓冲区为止，不会越界，也不会因此报错。
/// 每轮至少消耗一个输入字节，循环次数不超过输入长度（调用方已按输出大小给输入设了上限）。
/// </remarks>
internal static class TiffPackBits
{
    /// <summary>每处理这么多个控制字节检查一次取消。</summary>
    private const int CancellationInterval = 1 << 16;

    /// <summary>空操作的控制字节。</summary>
    private const sbyte NoOperation = -128;

    /// <summary>
    /// 解压到 <paramref name="output"/>，写满或输入用完即止。
    /// </summary>
    /// <param name="input">一个条带 / 分块的压缩数据。</param>
    /// <param name="output">解压缓冲区，大小由已校验的几何决定。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public static void Decode(ReadOnlySpan<byte> input, Span<byte> output, CancellationToken cancellationToken)
    {
        var read = 0;
        var written = 0;
        for (var step = 1; read < input.Length && written < output.Length; step++)
        {
            if (step % CancellationInterval == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var control = (sbyte)input[read++];
            if (control >= 0)
            {
                var count = Math.Min(control + 1, Math.Min(input.Length - read, output.Length - written));
                input.Slice(read, count).CopyTo(output[written..]);
                read += control + 1;
                written += count;
            }
            else if (control != NoOperation)
            {
                if (read >= input.Length)
                {
                    return;
                }

                var count = Math.Min(1 - control, output.Length - written);
                output.Slice(written, count).Fill(input[read++]);
                written += count;
            }
        }
    }
}
