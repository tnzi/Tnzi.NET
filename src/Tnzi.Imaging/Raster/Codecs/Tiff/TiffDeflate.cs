using System.IO.Compression;

namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// Deflate 解压（Compression 8 与 32946：一个 zlib 流，RFC 1950 / 1951）。
/// </summary>
/// <remarks>
/// 只读出解压缓冲区那么多字节就停：压缩比再高的「解压炸弹」也只能产出一个条带的数据，
/// 流里多出来的部分根本不会被解开。流提前结束时缓冲区剩下的部分保持为 0。
/// </remarks>
internal static class TiffDeflate
{
    /// <summary>
    /// 把 <paramref name="input"/> 里 <paramref name="offset"/> 起 <paramref name="count"/> 个字节解压到 <paramref name="output"/>。
    /// </summary>
    /// <exception cref="InvalidImageContentException">zlib 流损坏。</exception>
    /// <exception cref="OperationCanceledException">已取消（每次从解压流读一块之前检查）。</exception>
    public static void Decode(byte[] input, int offset, int count, Span<byte> output, CancellationToken cancellationToken)
    {
        try
        {
            using var source = new MemoryStream(input, offset, count, writable: false);
            using var inflater = new ZLibStream(source, CompressionMode.Decompress);

            // 每次 Read 要么前进、要么返回 0 结束：循环次数不超过输出字节数。
            var written = 0;
            while (written < output.Length)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var read = inflater.Read(output[written..]);
                if (read == 0)
                {
                    return;
                }

                written += read;
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            // 坏数据报 InvalidDataException；zlib 头要求预设字典（FDICT）等情况报 ZLibException，它是 IOException。
            // 两者都只能来自文件内容（输入是内存里的数组，没有真正的 I/O），一律是损坏。
            throw new InvalidImageContentException("A Deflate-compressed TIFF strip or tile is corrupt.", ex);
        }
    }
}
