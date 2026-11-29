namespace Tnzi.Imaging.Raster.Codecs.Jpeg;

/// <summary>
/// 扫描头（SOS 段，ITU-T T.81 B.2.3）：这个扫描覆盖哪些分量、用哪些 Huffman 表，渐进模式下还有频带与逐次逼近位。
/// </summary>
internal sealed class JpegScan
{
    /// <summary>一个扫描最多的分量数（B.2.3：Ns 在 1-4）。</summary>
    public const int MaxComponents = 4;

    /// <summary>交织扫描一个 MCU 最多的块数（B.2.3：各分量 Hi × Vi 之和不超过 10）。</summary>
    public const int MaxBlocksPerMcu = 10;

    /// <summary>逐次逼近位的上限（G.1.1.1.1：8 位精度下 Al 不超过 13）。</summary>
    public const int MaxApproximationBit = 13;

    /// <summary>Huffman 表编号的上限（0-3）。</summary>
    private const int MaxTableId = 3;

    private JpegScan(JpegComponent[] components, int spectralStart, int spectralEnd, int approximationHigh, int approximationLow)
    {
        Components = components;
        SpectralStart = spectralStart;
        SpectralEnd = spectralEnd;
        ApproximationHigh = approximationHigh;
        ApproximationLow = approximationLow;
    }

    /// <summary>扫描里的分量，按扫描头的顺序（交织扫描的 MCU 按这个顺序排列块）。</summary>
    public JpegComponent[] Components { get; }

    /// <summary>频带起点 Ss（之字形下标）。</summary>
    public int SpectralStart { get; }

    /// <summary>频带终点 Se。</summary>
    public int SpectralEnd { get; }

    /// <summary>上一次逼近的位 Ah（0 表示这是这个频带的第一个扫描）。</summary>
    public int ApproximationHigh { get; }

    /// <summary>这一次逼近的位 Al（系数左移的位数）。</summary>
    public int ApproximationLow { get; }

    /// <summary>是不是交织扫描（多于一个分量，MCU 由各分量的 Hi × Vi 个块组成）。</summary>
    public bool IsInterleaved => Components.Length > 1;

    /// <summary>
    /// 解析扫描头并按帧与当前的表校验。
    /// </summary>
    /// <param name="segment">段内容（不含长度字段）。</param>
    /// <param name="frame">帧头。</param>
    /// <param name="context">当前的解码状态（提供生效的 Huffman 表）。</param>
    /// <param name="data">整份文件（表定义在其中）。</param>
    /// <exception cref="InvalidImageContentException">字段越界、引用了不存在的分量或表、表不合法、渐进参数不合法。</exception>
    public static JpegScan Parse(ReadOnlySpan<byte> segment, JpegFrame frame, JpegDecodingContext context, ReadOnlySpan<byte> data)
    {
        if (segment.Length < 1)
        {
            throw new InvalidImageContentException("The JPEG scan header is truncated.");
        }

        var count = segment[0];
        if (count is 0 or > MaxComponents || segment.Length < 1 + (count * 2) + 3)
        {
            throw new InvalidImageContentException($"The JPEG scan header declares {count} components or is truncated.");
        }

        var components = new JpegComponent[count];
        var dcIds = new int[count];
        var acIds = new int[count];
        var blocksPerMcu = 0;
        for (var i = 0; i < count; i++)
        {
            var id = segment[1 + (i * 2)];
            var tables = segment[2 + (i * 2)];

            // 引用不存在的分量时没有可以写入的缓冲区；同一个分量出现两次会让它的块被解两遍、预测值互相覆盖
            var component = frame.FindComponent(id)
                            ?? throw new InvalidImageContentException($"A JPEG scan refers to component {id}, which the frame does not have.");
            if (Array.IndexOf(components, component, 0, i) >= 0)
            {
                throw new InvalidImageContentException($"A JPEG scan lists component {id} twice.");
            }

            dcIds[i] = tables >> 4;
            acIds[i] = tables & 0x0F;
            if (dcIds[i] > MaxTableId || acIds[i] > MaxTableId)
            {
                throw new InvalidImageContentException($"A JPEG scan selects Huffman table {Math.Max(dcIds[i], acIds[i])}; tables are numbered 0-3.");
            }

            components[i] = component;
            blocksPerMcu += component.HorizontalFactor * component.VerticalFactor;
        }

        if (count > 1 && blocksPerMcu > MaxBlocksPerMcu)
        {
            throw new InvalidImageContentException($"A JPEG scan interleaves {blocksPerMcu} blocks per MCU; at most 10 are allowed.");
        }

        var tail = 1 + (count * 2);
        var spectralStart = segment[tail];
        var spectralEnd = segment[tail + 1];
        var approximationHigh = segment[tail + 2] >> 4;
        var approximationLow = segment[tail + 2] & 0x0F;

        var scan = frame.IsProgressive
            ? CreateProgressive(components, spectralStart, spectralEnd, approximationHigh, approximationLow)
            : new JpegScan(components, 0, JpegZigZag.LastIndex, 0, 0); // 顺序模式这几个字段没有意义，按标准的固定值处理

        scan.SelectTables(dcIds, acIds, context, data, frame.IsProgressive);
        return scan;
    }

    /// <summary>
    /// 校验渐进扫描的参数（G.1.1.1.1）：DC 扫描只含系数 0、AC 扫描只含一个分量且频带在 1-63 之内，
    /// 细化扫描每次只细化一位。
    /// </summary>
    private static JpegScan CreateProgressive(JpegComponent[] components, int spectralStart, int spectralEnd, int approximationHigh, int approximationLow)
    {
        var isDc = spectralStart == 0;
        var bad = isDc
            ? spectralEnd != 0
            : spectralEnd < spectralStart || spectralEnd > JpegZigZag.LastIndex || components.Length != 1;

        bad |= approximationLow > MaxApproximationBit;
        bad |= approximationHigh != 0 && approximationLow != approximationHigh - 1;

        if (bad)
        {
            throw new InvalidImageContentException(
                $"A progressive JPEG scan has invalid parameters (Ss={spectralStart}, Se={spectralEnd}, Ah={approximationHigh}, Al={approximationLow}).");
        }

        return new JpegScan(components, spectralStart, spectralEnd, approximationHigh, approximationLow);
    }

    /// <summary>
    /// 为每个分量选定这个扫描要用的表，并确认它们已经定义且合法：用到的表缺失时，扫描没法解码。
    /// </summary>
    private void SelectTables(int[] dcIds, int[] acIds, JpegDecodingContext context, ReadOnlySpan<byte> data, bool progressive)
    {
        var needsDc = !progressive || (SpectralStart == 0 && ApproximationHigh == 0);
        var needsAc = !progressive || SpectralStart > 0;

        for (var i = 0; i < Components.Length; i++)
        {
            var dc = needsDc ? context.GetHuffmanTable(data, isDc: true, dcIds[i]) : null;
            var ac = needsAc ? context.GetHuffmanTable(data, isDc: false, acIds[i]) : null;
            if ((needsDc && dc is null) || (needsAc && ac is null))
            {
                throw new InvalidImageContentException("A JPEG scan uses a Huffman table that has not been defined.");
            }

            Components[i].DcTable = dc;
            Components[i].AcTable = ac;
        }
    }
}
