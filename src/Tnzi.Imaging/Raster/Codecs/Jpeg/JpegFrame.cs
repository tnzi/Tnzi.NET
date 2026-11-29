namespace Tnzi.Imaging.Raster.Codecs.Jpeg;

/// <summary>
/// 帧头（SOFn 段，ITU-T T.81 B.2.2）：编码方式、尺寸与分量，以及由它们推出的 MCU 布局。
/// </summary>
/// <remarks>
/// <para>
/// 只接受 8 位精度的 Huffman 编码 DCT 帧：基线（SOF0）、扩展顺序（SOF1）与渐进（SOF2）。
/// 无损、分层、算术编码与 12 位精度都是合法的 JPEG，但几乎不出现在照片与扫描件里，按「不支持的变体」拒绝。
/// </para>
/// <para>
/// 解析只读段里的字段、校验它们的取值范围，不分配任何与尺寸成正比的内存：分量缓冲区等到解码器调用过
/// <see cref="ImageDecodeOptions.EnsureWithinLimit"/> 之后才分配。
/// </para>
/// </remarks>
internal sealed class JpegFrame
{
    /// <summary>唯一支持的样本精度（位）。</summary>
    public const int SupportedPrecision = 8;

    /// <summary>帧头固定部分的长度：精度 1 + 高 2 + 宽 2 + 分量数 1（B.2.2）。</summary>
    private const int FixedLength = 6;

    /// <summary>每个分量的描述：Ci、Hi/Vi、Tqi 各一个字节。</summary>
    private const int ComponentLength = 3;

    /// <summary>量化表编号的上限（B.2.2：Tq 在 0-3）。</summary>
    private const int MaxTableId = 3;

    private JpegFrame(bool isProgressive, int width, int height, JpegComponent[] components)
    {
        IsProgressive = isProgressive;
        Width = width;
        Height = height;
        Components = components;

        foreach (var component in components)
        {
            MaxHorizontalFactor = Math.Max(MaxHorizontalFactor, component.HorizontalFactor);
            MaxVerticalFactor = Math.Max(MaxVerticalFactor, component.VerticalFactor);
        }

        McusPerLine = (Width + (JpegComponent.BlockEdge * MaxHorizontalFactor) - 1) / (JpegComponent.BlockEdge * MaxHorizontalFactor);
        McuRows = (Height + (JpegComponent.BlockEdge * MaxVerticalFactor) - 1) / (JpegComponent.BlockEdge * MaxVerticalFactor);

        foreach (var component in components)
        {
            component.ComputeLayout(Width, Height, MaxHorizontalFactor, MaxVerticalFactor, McusPerLine, McuRows);
        }
    }

    /// <summary>是不是渐进模式（SOF2）。</summary>
    public bool IsProgressive { get; }

    /// <summary>宽度（像素）。</summary>
    public int Width { get; }

    /// <summary>高度（像素）。</summary>
    public int Height { get; }

    /// <summary>分量，按帧头里的顺序。</summary>
    public JpegComponent[] Components { get; }

    /// <summary>最大水平采样因子 Hmax。</summary>
    public int MaxHorizontalFactor { get; }

    /// <summary>最大垂直采样因子 Vmax。</summary>
    public int MaxVerticalFactor { get; }

    /// <summary>每行的 MCU 数（交织扫描）。</summary>
    public int McusPerLine { get; }

    /// <summary>MCU 行数（交织扫描）。</summary>
    public int McuRows { get; }

    /// <summary>
    /// 全部分量补齐到 MCU 之后的样本总数：解码要为每个分量分配这么多字节的样本平面（渐进模式再加两倍的系数）。
    /// </summary>
    public long PaddedSamples
    {
        get
        {
            long total = 0;
            foreach (var component in Components)
            {
                total += component.PaddedSamples;
            }

            return total;
        }
    }

    /// <summary>全部分量补齐到 MCU 之后的块数（扫描工作量预算的基数）。</summary>
    public long PaddedBlocks => PaddedSamples / JpegZigZag.BlockSize;

    /// <summary>按标识符找分量；没有时返回 null。</summary>
    public JpegComponent? FindComponent(int id)
    {
        foreach (var component in Components)
        {
            if (component.Id == id)
            {
                return component;
            }
        }

        return null;
    }

    /// <summary>
    /// 是不是一个帧头标记（SOF0-SOF15，不含 DHT、JPG 与 DAC 这三个夹在其中的码）。
    /// </summary>
    public static bool IsFrameMarker(byte marker) =>
        marker is >= JpegMarker.Sof0 and <= JpegMarker.Sof15
        && marker is not JpegMarker.Dht and not JpegMarker.Jpg and not JpegMarker.Dac;

    /// <summary>
    /// 解析一个帧头段。
    /// </summary>
    /// <param name="marker">SOFn 标记码。</param>
    /// <param name="segment">段内容（不含长度字段）。</param>
    /// <exception cref="UnknownImageFormatException">不支持的编码方式或精度。</exception>
    /// <exception cref="InvalidImageContentException">字段越界或自相矛盾。</exception>
    public static JpegFrame Parse(byte marker, ReadOnlySpan<byte> segment)
    {
        EnsureSupportedProcess(marker);

        if (segment.Length < FixedLength)
        {
            throw new InvalidImageContentException("The JPEG frame header is truncated.");
        }

        var precision = segment[0];
        if (precision != SupportedPrecision)
        {
            throw new UnknownImageFormatException($"JPEG images with {precision}-bit samples are not supported; only 8-bit JPEG is.");
        }

        var height = BinaryPrimitives.ReadUInt16BigEndian(segment[1..]);
        var width = BinaryPrimitives.ReadUInt16BigEndian(segment[3..]);
        var count = segment[5];

        if (height == 0)
        {
            // 高度为 0 表示行数在第一个扫描之后的 DNL 段里给出（B.2.5），几乎没有编码器这样写
            throw new UnknownImageFormatException("JPEG images that declare their height in a DNL segment are not supported.");
        }

        if (width == 0)
        {
            throw new InvalidImageContentException("The JPEG frame header declares a width of 0.");
        }

        if (count is not (1 or 3 or 4))
        {
            throw count == 0
                ? new InvalidImageContentException("The JPEG frame header declares no components.")
                : new UnknownImageFormatException($"JPEG images with {count} color components are not supported (only 1, 3 or 4).");
        }

        if (segment.Length < FixedLength + (count * ComponentLength))
        {
            throw new InvalidImageContentException("The JPEG frame header is shorter than its component list.");
        }

        var components = new JpegComponent[count];
        for (var i = 0; i < count; i++)
        {
            var at = FixedLength + (i * ComponentLength);
            var id = segment[at];
            var horizontal = segment[at + 1] >> 4;
            var vertical = segment[at + 1] & 0x0F;
            var table = segment[at + 2];

            // 采样因子决定块布局与上采样的倍率：0 会让 MCU 的宽度为 0（除以零、空转），大于 4 超出标准且放大缓冲区
            if (horizontal is < JpegComponent.MinSamplingFactor or > JpegComponent.MaxSamplingFactor
                || vertical is < JpegComponent.MinSamplingFactor or > JpegComponent.MaxSamplingFactor)
            {
                throw new InvalidImageContentException($"JPEG component {id} declares sampling factors {horizontal}x{vertical}; each must be 1-4.");
            }

            if (table > MaxTableId)
            {
                throw new InvalidImageContentException($"JPEG component {id} refers to quantization table {table}; tables are numbered 0-3.");
            }

            for (var j = 0; j < i; j++)
            {
                if (components[j].Id == id)
                {
                    throw new InvalidImageContentException($"The JPEG frame header lists component {id} twice.");
                }
            }

            components[i] = new JpegComponent(i, id, horizontal, vertical, table);
        }

        return new JpegFrame(marker == JpegMarker.Sof2, width, height, components);
    }

    /// <summary>
    /// 只接受 SOF0 / SOF1 / SOF2；其余帧类型给出具体的不支持原因。
    /// </summary>
    private static void EnsureSupportedProcess(byte marker)
    {
        switch (marker)
        {
            case JpegMarker.Sof0:
            case JpegMarker.Sof1:
            case JpegMarker.Sof2:
                return;
            case JpegMarker.Sof3:
                throw new UnknownImageFormatException("Lossless JPEG (SOF3) is not supported.");
            case >= JpegMarker.Sof5 and <= JpegMarker.Sof7:
                throw new UnknownImageFormatException("Hierarchical (differential) JPEG is not supported.");
            default:
                throw new UnknownImageFormatException("Arithmetic-coded JPEG is not supported.");
        }
    }
}
