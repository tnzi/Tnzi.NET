namespace Tnzi.Imaging.Raster.Codecs.Jpeg;

/// <summary>
/// 一次解码（或识别）过程中由各个标记段累积起来的状态：量化表、Huffman 表、重启间隔、颜色标记、方向与帧头。
/// </summary>
/// <remarks>
/// 每次调用新建一份，解码器本身因此无状态、可以被并发调用。表可以在扫描之间被重新定义，所以按「当前生效」保存。
/// </remarks>
internal sealed class JpegDecodingContext
{
    /// <summary>量化表与 Huffman 表的槽位数（编号 0-3）。</summary>
    public const int TableSlots = 4;

    /// <summary>DQT 段里一张 8 位精度表的长度：标志 1 + 64。</summary>
    private const int Quantization8BitLength = 1 + JpegZigZag.BlockSize;

    /// <summary>DQT 段里一张 16 位精度表的长度：标志 1 + 128。</summary>
    private const int Quantization16BitLength = 1 + (2 * JpegZigZag.BlockSize);

    /// <summary>DHT 段里一张表的固定部分：标志 1 + 16 个码长计数。</summary>
    private const int HuffmanHeaderLength = 1 + JpegHuffmanTable.MaxCodeLength;

    /// <summary>DRI 段的内容长度（B.2.4.4）。</summary>
    private const int RestartSegmentLength = 2;

    /// <summary>APP14 Adobe 段的最短长度："Adobe" 5 + 版本 2 + 两个标志字 4 + 变换 1。</summary>
    private const int AdobeSegmentLength = 12;

    /// <summary>Adobe 段里颜色变换字节的位置。</summary>
    private const int AdobeTransformOffset = 11;

    /// <summary>Adobe 颜色变换：0 = 不变换（RGB 或 CMYK）。</summary>
    private const int AdobeTransformNone = 0;

    /// <summary>分量标识符 'R'、'G'、'B'：没有 JFIF / Adobe 标记时，用它们表示不做颜色变换的 RGB。</summary>
    private static ReadOnlySpan<byte> RgbComponentIds => "RGB"u8;

    private static ReadOnlySpan<byte> JfifSignature => "JFIF\0"u8;

    private static ReadOnlySpan<byte> AdobeSignature => "Adobe"u8;

    /// <summary>
    /// 当前生效的量化表定义在文件里的位置（指向 Pq/Tq 字节），-1 表示没有定义；下标是表编号。
    /// </summary>
    /// <remarks>
    /// 定义段只记位置、不建表：表在一个扫描真正用到它时才从文件里读出来（量化表锁定进分量，Huffman 表建好查找表后缓存）。
    /// 否则一个塞满几十万个 DHT 段的文件，每个 18 字节的段都要建一张 1 KB 多的查找表，识别时也一样，
    /// 输入里的每个字节都换来几十倍的分配；没被任何扫描用到的表（包括损坏的）从头到尾都不会被处理，与常见解码器在扫描开始时才校验表的做法一致。
    /// </remarks>
    private readonly int[] _quantizationOffsets = [-1, -1, -1, -1];

    private readonly int[] _dcTableOffsets = [-1, -1, -1, -1];

    private readonly int[] _acTableOffsets = [-1, -1, -1, -1];

    private readonly JpegHuffmanTable?[] _dcTables = new JpegHuffmanTable[TableSlots];

    private readonly JpegHuffmanTable?[] _acTables = new JpegHuffmanTable[TableSlots];

    /// <summary>重启间隔（MCU 数），0 表示没有。</summary>
    public int RestartInterval { get; private set; }

    /// <summary>是否见过 JFIF 的 APP0 段。</summary>
    public bool HasJfif { get; private set; }

    /// <summary>Adobe APP14 段的颜色变换；没有这个段时为 null。</summary>
    public int? AdobeTransform { get; private set; }

    /// <summary>Exif 方向标记；没有时为 1。</summary>
    public int Orientation { get; private set; } = OrientationTransform.Normal;

    /// <summary>是否已经读过一个 Exif 段（只用第一个）。</summary>
    public bool HasExif { get; private set; }

    /// <summary>帧头；还没读到时为 null。</summary>
    public JpegFrame? Frame { get; set; }

    /// <summary>已经解码的扫描个数。</summary>
    public int DecodedScans { get; set; }

    /// <summary>读到过的扫描头个数（包括被忽略的扫描）；一旦读到过，之后的应用段（JFIF、Exif、Adobe）不再理会。</summary>
    public int ScanHeaders { get; set; }

    /// <summary>
    /// 剩下的块处理预算：接受一个扫描时扣掉它要走过的块数，不够扣时这个扫描整个跳过。在第一个扫描分配缓冲区时设定。
    /// </summary>
    public long RemainingBlockVisits { get; set; }

    /// <summary>
    /// 读一个 DQT 段（B.2.4.1）：一个段里可以有多张表，每张表 8 位或 16 位精度。只校验结构、记下每张表的位置。
    /// </summary>
    /// <param name="data">整份文件。</param>
    /// <param name="start">段内容的起点（长度字段之后）。</param>
    /// <param name="length">段内容的长度。</param>
    public void ReadQuantizationTables(ReadOnlySpan<byte> data, int start, int length)
    {
        var position = start;
        var end = start + length;
        while (position < end)
        {
            var precision = data[position] >> 4;
            var id = data[position] & 0x0F;
            var tableLength = precision == 0 ? Quantization8BitLength : Quantization16BitLength;

            if (precision > 1 || id >= TableSlots)
            {
                throw new InvalidImageContentException($"A JPEG quantization table has precision flag {precision} and id {id}; expected 0-1 and 0-3.");
            }

            if (end - position < tableLength)
            {
                throw new InvalidImageContentException("A JPEG quantization table is truncated.");
            }

            _quantizationOffsets[id] = position;
            position += tableLength;
        }
    }

    /// <summary>
    /// 读出编号为 <paramref name="id"/> 的量化表（自然顺序，新数组）；没有定义时返回 null。
    /// </summary>
    public ushort[]? CreateQuantizationTable(ReadOnlySpan<byte> data, int id)
    {
        var offset = _quantizationOffsets[id];
        if (offset < 0)
        {
            return null;
        }

        var sixteenBit = data[offset] >> 4 != 0;
        var values = data[(offset + 1)..];
        var natural = JpegZigZag.ToNatural;
        var table = new ushort[JpegZigZag.BlockSize];
        for (var k = 0; k < JpegZigZag.BlockSize; k++)
        {
            table[natural[k]] = sixteenBit ? BinaryPrimitives.ReadUInt16BigEndian(values[(2 * k)..]) : values[k];
        }

        return table;
    }

    /// <summary>
    /// 读一个 DHT 段（B.2.4.2）：一个段里可以有多张表；每张表的符号个数由它自己的码长计数给出，
    /// 先确认计数之和不超过 256、符号表在段内，再记下这张表的位置。前缀码的校验在表第一次被扫描用到时进行。
    /// </summary>
    /// <param name="data">整份文件。</param>
    /// <param name="start">段内容的起点（长度字段之后）。</param>
    /// <param name="length">段内容的长度。</param>
    public void ReadHuffmanTables(ReadOnlySpan<byte> data, int start, int length)
    {
        var position = start;
        var end = start + length;
        while (position < end)
        {
            if (end - position < HuffmanHeaderLength)
            {
                throw new InvalidImageContentException("A JPEG Huffman table is truncated.");
            }

            var tableClass = data[position] >> 4;
            var id = data[position] & 0x0F;
            if (tableClass > 1 || id >= TableSlots)
            {
                throw new InvalidImageContentException($"A JPEG Huffman table has class {tableClass} and id {id}; expected 0-1 and 0-3.");
            }

            var total = CountSymbols(data.Slice(position + 1, JpegHuffmanTable.MaxCodeLength));
            if (total > JpegHuffmanTable.MaxSymbols)
            {
                throw new InvalidImageContentException($"A JPEG Huffman table declares {total} symbols, more than the 256 allowed.");
            }

            if (end - position < HuffmanHeaderLength + total)
            {
                throw new InvalidImageContentException("A JPEG Huffman table is shorter than its symbol list.");
            }

            if (tableClass == 0)
            {
                _dcTableOffsets[id] = position;
                _dcTables[id] = null;
            }
            else
            {
                _acTableOffsets[id] = position;
                _acTables[id] = null;
            }

            position += HuffmanHeaderLength + total;
        }
    }

    /// <summary>
    /// 当前生效的 Huffman 表：第一次用到时从文件里读出、校验并建好查找表，之后直接复用，直到被重新定义。
    /// </summary>
    /// <param name="data">整份文件。</param>
    /// <param name="isDc">要 DC 表还是 AC 表。</param>
    /// <param name="id">表编号 0-3。</param>
    /// <returns>表；没有定义时为 null。</returns>
    /// <exception cref="InvalidImageContentException">表不是合法的前缀码，或 DC 符号过大。</exception>
    public JpegHuffmanTable? GetHuffmanTable(ReadOnlySpan<byte> data, bool isDc, int id)
    {
        var cache = isDc ? _dcTables : _acTables;
        if (cache[id] is { } built)
        {
            return built;
        }

        var offset = (isDc ? _dcTableOffsets : _acTableOffsets)[id];
        if (offset < 0)
        {
            return null;
        }

        var counts = data.Slice(offset + 1, JpegHuffmanTable.MaxCodeLength);
        var values = data.Slice(offset + HuffmanHeaderLength, CountSymbols(counts));
        return cache[id] = JpegHuffmanTable.Create(counts, values, isDc);
    }

    private static int CountSymbols(ReadOnlySpan<byte> counts)
    {
        var total = 0;
        foreach (var count in counts)
        {
            total += count;
        }

        return total;
    }

    /// <summary>读一个 DRI 段（B.2.4.4）。</summary>
    public void ReadRestartInterval(ReadOnlySpan<byte> segment)
    {
        if (segment.Length != RestartSegmentLength)
        {
            throw new InvalidImageContentException("The JPEG restart interval segment has the wrong length.");
        }

        RestartInterval = BinaryPrimitives.ReadUInt16BigEndian(segment);
    }

    /// <summary>
    /// 读一个应用段：APP0 的 JFIF 标记、APP1 的 Exif（只认第一个）、APP14 的 Adobe 标记；其余忽略。
    /// </summary>
    /// <remarks>
    /// 三者都只认第一个扫描头之前的：浏览器（libjpeg-turbo）读到第一个扫描头时就定下颜色空间与方向，
    /// 识别也在那里停下。扫描之间或之后出现的 JFIF / Adobe 段照用的话，同一个文件在服务端解出的颜色与页面上显示的不同；
    /// 照用 Exif 的话，解码与识别报出的尺寸对不上。
    /// </remarks>
    public void ReadApplicationSegment(byte marker, ReadOnlySpan<byte> segment)
    {
        if (ScanHeaders > 0)
        {
            return;
        }

        switch (marker)
        {
            case JpegMarker.App0 when segment.StartsWith(JfifSignature):
                HasJfif = true;
                break;

            case JpegMarker.App1 when !HasExif && segment.StartsWith(ExifOrientationReader.ExifPrefix):
                HasExif = true;
                Orientation = ExifOrientationReader.Read(segment);
                break;

            case JpegMarker.App14 when segment.Length >= AdobeSegmentLength && segment.StartsWith(AdobeSignature):
                AdobeTransform = segment[AdobeTransformOffset];
                break;
        }
    }

    /// <summary>
    /// 按分量数、JFIF / Adobe 标记与分量标识符推断颜色空间。
    /// </summary>
    /// <remarks>
    /// 优先级与常见解码器一致：三分量时 JFIF 标记意味着 YCbCr；否则看 Adobe 变换（0 为 RGB，其余按 YCbCr）；
    /// 两者都没有时，标识符为 'R'、'G'、'B' 的是 RGB，其余按 YCbCr。四分量时 Adobe 变换 0 是 CMYK、
    /// 其它变换值是 YCCK，没有 Adobe 标记的按 CMYK。
    /// </remarks>
    public JpegColorSpace ResolveColorSpace(JpegFrame frame)
    {
        var components = frame.Components;
        switch (components.Length)
        {
            case 1:
                return JpegColorSpace.Grayscale;

            case 3:
                if (HasJfif)
                {
                    return JpegColorSpace.YCbCr;
                }

                if (AdobeTransform is { } transform)
                {
                    return transform == AdobeTransformNone ? JpegColorSpace.Rgb : JpegColorSpace.YCbCr;
                }

                var ids = RgbComponentIds;
                return components[0].Id == ids[0] && components[1].Id == ids[1] && components[2].Id == ids[2]
                    ? JpegColorSpace.Rgb
                    : JpegColorSpace.YCbCr;

            default:
                return AdobeTransform is null or AdobeTransformNone ? JpegColorSpace.Cmyk : JpegColorSpace.Ycck;
        }
    }
}
