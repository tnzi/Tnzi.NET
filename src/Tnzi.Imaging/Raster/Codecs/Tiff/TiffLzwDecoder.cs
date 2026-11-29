namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// TIFF 的 LZW 解压（TIFF 6.0 第 13 节）：码字高位在前，宽 9 到 12 位，「提前一个码」加宽。
/// </summary>
/// <remarks>
/// <para>
/// 字典有 4096 项：0-255 是单字节，256 是清表码，257 是结束码，新词条从 258 起。
/// 每个词条记成「它在输出里第一次出现的位置与长度」：新词条 = 上一个串 + 当前串的第一个字节，
/// 而这两个串在输出里本来就是挨着的，所以解一个码就是把输出里更早的一段复制到末尾，不需要逐字节回溯前缀链。
/// </para>
/// <para>
/// 安全边界：
/// </para>
/// <list type="bullet">
/// <item>输出写满（一个条带 / 分块的大小）即停，后面还有多少码都不再读，也不报错：
/// 一个几 KB 的流不管能「解出」多少数据，最多只产出一个条带。</item>
/// <item>字典满了（4096 项）就不再加词条，码宽停在 12 位，下标永远在表内。</item>
/// <item>码字大于下一个空闲词条是损坏；清表后的第一个码必须是单字节码。</item>
/// <item>每个码至少消耗 9 位输入，循环次数不超过输入位数 / 9；而输入已由调用方按输出大小截断（连续的清表码也只能空转这么多次）。</item>
/// </list>
/// <para>
/// 旧式的低位在前 LZW（TIFF 5.0 时代某些写入器的产物，libtiff 称为 compat 模式）不支持：
/// 它的流以字节 0x00 开头、第二个字节最低位为 1（低位在前的清表码），按这个特征识别并拒绝。
/// </para>
/// <para>
/// 一个实例在一次解码里复用（词条表 32 KB），不跨线程共享。
/// </para>
/// </remarks>
internal sealed class TiffLzwDecoder
{
    /// <summary>清表码。</summary>
    private const int ClearCode = 256;

    /// <summary>结束码（EOI）。</summary>
    private const int EndOfInformation = 257;

    /// <summary>第一个可分配的词条。</summary>
    private const int FirstFreeCode = 258;

    /// <summary>字典容量（12 位码）。</summary>
    private const int TableSize = 4096;

    /// <summary>初始码宽。</summary>
    private const int MinCodeWidth = 9;

    /// <summary>最大码宽。</summary>
    private const int MaxCodeWidth = 12;

    /// <summary>每读这么多个码检查一次取消。</summary>
    private const int CancellationInterval = 1 << 16;

    private readonly int[] _start = new int[TableSize];
    private readonly int[] _length = new int[TableSize];

    /// <summary>
    /// 是不是旧式（低位在前）的 LZW 流。
    /// </summary>
    public static bool IsOldStyle(ReadOnlySpan<byte> input) => input.Length >= 2 && input[0] == 0 && (input[1] & 1) == 1;

    /// <summary>
    /// 解压一个条带 / 分块，写满 <paramref name="output"/> 或遇到结束码、输入用完即止；剩余部分保持原样（调用方已清零）。
    /// </summary>
    /// <exception cref="UnknownImageFormatException">旧式 LZW。</exception>
    /// <exception cref="InvalidImageContentException">码字引用了还不存在的词条。</exception>
    /// <exception cref="OperationCanceledException">已取消。</exception>
    public void Decode(ReadOnlySpan<byte> input, Span<byte> output, CancellationToken cancellationToken)
    {
        if (IsOldStyle(input))
        {
            throw new UnknownImageFormatException("Old-style (LSB-first) LZW-compressed TIFF is not supported.");
        }

        var codeWidth = MinCodeWidth;
        var nextCode = FirstFreeCode;
        var written = 0;
        var previousStart = -1;
        var previousLength = 0;

        // 位缓冲：高位在前，按字节补充；缓冲里的位不够一个码且输入已用完，就是数据结束。
        ulong buffer = 0;
        var buffered = 0;
        var read = 0;
        var codes = 0;

        while (written < output.Length)
        {
            if (++codes % CancellationInterval == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            while (buffered < codeWidth && read < input.Length)
            {
                buffer = (buffer << 8) | input[read++];
                buffered += 8;
            }

            if (buffered < codeWidth)
            {
                return;
            }

            buffered -= codeWidth;
            var code = (int)(buffer >> buffered) & ((1 << codeWidth) - 1);

            if (code == ClearCode)
            {
                codeWidth = MinCodeWidth;
                nextCode = FirstFreeCode;
                previousStart = -1;
                continue;
            }

            if (code == EndOfInformation)
            {
                return;
            }

            var start = written;
            int length;
            if (code < ClearCode)
            {
                output[written] = (byte)code;
                length = 1;
            }
            else if (previousStart < 0)
            {
                throw new InvalidImageContentException("A TIFF LZW stream starts with a code that is not a literal.");
            }
            else if (code < nextCode)
            {
                length = _length[code];
                Copy(output, _start[code], length, written);
            }
            else if (code == nextCode)
            {
                // KwKwK：码字正好是将要加入的词条，即上一个串加上它自己的第一个字节。
                length = previousLength + 1;
                Copy(output, previousStart, previousLength, written);
                if (written + previousLength < output.Length)
                {
                    output[written + previousLength] = output[previousStart];
                }
            }
            else
            {
                throw new InvalidImageContentException($"A TIFF LZW stream refers to code {code} before it is defined.");
            }

            if (previousStart >= 0 && nextCode < TableSize)
            {
                // 新词条 = 上一个串 + 当前串的第一个字节；它们在输出里相邻，记下起点与长度即可。
                _start[nextCode] = previousStart;
                _length[nextCode] = previousLength + 1;
                nextCode++;

                // TIFF 的 LZW 比 GIF 早一个码加宽：下一个空闲词条到达 2^宽度 - 1 时就换宽码。
                if (nextCode >= (1 << codeWidth) - 1 && codeWidth < MaxCodeWidth)
                {
                    codeWidth++;
                }
            }

            previousStart = start;
            previousLength = length;
            written = (int)Math.Min((long)written + length, output.Length);
        }
    }

    /// <summary>
    /// 把输出里 <paramref name="source"/> 起的 <paramref name="length"/> 个字节复制到 <paramref name="destination"/>，
    /// 超出缓冲区的部分丢弃。来源区间总在目标之前、且不重叠（词条只引用已经写出的串）。
    /// </summary>
    private static void Copy(Span<byte> output, int source, int length, int destination)
    {
        var count = Math.Min(length, output.Length - destination);
        if (count <= 0)
        {
            return;
        }

        if (count <= 8)
        {
            for (var i = 0; i < count; i++)
            {
                output[destination + i] = output[source + i];
            }

            return;
        }

        output.Slice(source, count).CopyTo(output.Slice(destination, count));
    }
}
