namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// 解压一个条带或分块：位序反转、按压缩方式解压、撤销预测器。
/// </summary>
/// <remarks>
/// <para>
/// 输出缓冲区由调用方按已校验的几何分配（该条带 / 分块的行数 × <see cref="TiffImageLayout.SegmentRowBytes"/>），
/// 解压前先清零。每一种解压器都只往这个缓冲区里写、写满即停，压缩数据声称有多少都一样；
/// 压缩数据提前结束时，没写到的部分保持为 0（传真数据里就是白色）。
/// </para>
/// <para>
/// <b>每个条带 / 分块交给解压器的输入有上限</b>（<see cref="MaxInput"/>）：按这种压缩方式的最坏合法膨胀率，
/// 由它解压后的大小推出。超出部分不可能是解出这一段所需的数据（合法数据在那之前就已经写满了输出），直接不看。
/// 于是一个条带的解压工作量只与它的输出成正比，而不是与它声明的字节数成正比：
/// 几千个条带指向同一段几百 KB 的数据（文件只有几百 KB，声明的输入总量却是 GB 级），
/// 再配上解压器里「消耗输入却不产出」的路径（传真里找不到 EOL、长度为 0 的游程、LZW 连续清表、PackBits 空操作），
/// 也只能换来与输出像素成正比的工作。这里刻意不拒绝条带重叠：有写入器让内容相同的空白分块共用一份数据。
/// </para>
/// <para>
/// 一个实例在一次解码里复用解压器的工作表与输入副本（FillOrder = 2 的反转、Deflate 需要的数组），
/// 不跨线程共享；<see cref="TiffDecoder"/> 每次解码新建一个。
/// </para>
/// </remarks>
internal sealed class TiffSegmentDecoder
{
    /// <summary>
    /// 每段输入上限里的固定余量：zlib 头尾（6 字节）、传真的 RTC（6 个 EOL，9 字节）/ EOFB、LZW 的清表码与结束码等。
    /// 刻意不大：条带可以多达几万个，余量乘上条带数就是不产出像素也能消耗的输入。
    /// </summary>
    private const int InputSlack = 64;

    private readonly TiffImageLayout _layout;
    private readonly int _rowBytes;
    private readonly TiffLzwDecoder? _lzw;
    private readonly CcittDecoder? _ccitt;
    private byte[] _input = [];

    /// <summary>
    /// 为一份布局新建解压器。
    /// </summary>
    /// <param name="layout">已校验的布局。</param>
    /// <param name="rowBytes">解压缓冲区每行字节数（<see cref="TiffImageLayout.SegmentRowBytes"/>，已确认放得进 int）。</param>
    public TiffSegmentDecoder(TiffImageLayout layout, int rowBytes)
    {
        Check.NotNull(layout);
        Check.GreaterThan(rowBytes, 0);

        _layout = layout;
        _rowBytes = rowBytes;
        _lzw = layout.Compression == TiffCompression.Lzw ? new TiffLzwDecoder() : null;
        _ccitt = layout.Compression is TiffCompression.CcittRle or TiffCompression.CcittT4 or TiffCompression.CcittT6
            ? new CcittDecoder(layout.SegmentWidth)
            : null;
    }

    /// <summary>
    /// 解压一个条带 / 分块。
    /// </summary>
    /// <param name="compressed">它在文件里的压缩数据。</param>
    /// <param name="output">解压缓冲区：<paramref name="rows"/> × 行字节数。</param>
    /// <param name="rows">行数。</param>
    /// <param name="cancellationToken">取消令牌（传真数据逐行检查）。</param>
    public void Decode(ReadOnlySpan<byte> compressed, Span<byte> output, int rows, CancellationToken cancellationToken)
    {
        output.Clear();

        var limit = MaxInput(_layout.Compression, output.Length, rows, _layout.SegmentWidth);
        if (compressed.Length > limit)
        {
            compressed = compressed[..(int)limit];
        }

        var needsArray = _layout.ReverseBitOrder || _layout.Compression == TiffCompression.Deflate;
        if (needsArray)
        {
            // 副本按本条带（已截到输入上限）的压缩长度分配，之后的条带复用，只在遇到更长的条带时重新分配。
            if (_input.Length < compressed.Length)
            {
                _input = new byte[compressed.Length];
            }

            var copy = _input.AsSpan(0, compressed.Length);
            if (_layout.ReverseBitOrder)
            {
                TiffBitOrder.Reverse(compressed, copy);
            }
            else
            {
                compressed.CopyTo(copy);
            }

            compressed = copy;
        }

        switch (_layout.Compression)
        {
            case TiffCompression.None:
                compressed[..Math.Min(compressed.Length, output.Length)].CopyTo(output);
                break;

            case TiffCompression.PackBits:
                TiffPackBits.Decode(compressed, output, cancellationToken);
                break;

            case TiffCompression.Lzw:
                _lzw!.Decode(compressed, output, cancellationToken);
                break;

            case TiffCompression.Deflate:
                TiffDeflate.Decode(_input, 0, compressed.Length, output, cancellationToken);
                break;

            default:
                _ccitt!.Decode(_layout.Compression, _layout.T4TwoDimensional, compressed, output, rows, _rowBytes, cancellationToken);
                break;
        }

        if (_layout.HorizontalPredictor)
        {
            var samplesPerRow = _layout.SegmentWidth * _layout.SamplesPerBufferPixel;
            TiffPredictor.Undo(output, rows, _rowBytes, samplesPerRow, _layout.SamplesPerBufferPixel, _layout.BitsPerSample, _layout.ByteOrder);
        }
    }

    /// <summary>
    /// 一个条带 / 分块最多交给解压器多少字节：这种压缩方式在最坏的合法编码下，解出 <paramref name="outputBytes"/> 需要的输入，再加固定余量。
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>不压缩：正好是输出大小。</item>
    /// <item>PackBits：每个长度为 1 的字面串 2 字节，即输出的 2 倍。</item>
    /// <item>LZW：每个码最多 12 位、至少产出 1 字节，即输出的 1.5 倍。</item>
    /// <item>Deflate：存储块与固定霍夫曼的膨胀都远小于 1.2 倍，按 2 倍留足。</item>
    /// <item>CCITT：一个像素的游程最长 13 位码（终止码加组合码也不超过），每行再加 EOL、填充位与标记位，按每像素 2 字节、每行 8 字节算。</item>
    /// </list>
    /// </remarks>
    public static long MaxInput(TiffCompression compression, int outputBytes, int rows, int rowWidth) => compression switch
    {
        TiffCompression.None => outputBytes,
        TiffCompression.Lzw => ((3L * outputBytes) / 2) + InputSlack,
        TiffCompression.PackBits or TiffCompression.Deflate => (2L * outputBytes) + InputSlack,
        _ => ((long)rows * ((2L * rowWidth) + 8)) + InputSlack
    };
}
