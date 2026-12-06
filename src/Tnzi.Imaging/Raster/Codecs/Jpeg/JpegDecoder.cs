namespace Tnzi.Imaging.Raster.Codecs.Jpeg;

/// <summary>
/// JPEG 解码器（ITU-T T.81 / JFIF 1.02）：基线、扩展顺序与渐进的 8 位 Huffman 编码 DCT 图像。
/// </summary>
/// <remarks>
/// <para>
/// 支持灰度、YCbCr、RGB、CMYK 与 YCCK（后两者按 Adobe 反相约定），任意合法的采样因子组合（1-4），
/// 重启间隔（标记缺失或错位时重新同步），渐进模式的频带选择与逐次逼近，以及 Exif 方向标记。
/// 无损、分层、算术编码与 12 位精度按 <see cref="UnknownImageFormatException"/> 拒绝。
/// </para>
/// <para>
/// 截断的文件不失败：熵编码数据在哪里结束，那之后的块就按全 0 系数（中灰）输出，与常见解码器的做法一致，
/// 因为上传中断的照片前半张通常仍然有用。完全没有帧头或者没有任何扫描时才算损坏。
/// </para>
/// <para>
/// 内存：读到帧头之后先按声明的尺寸调用 <see cref="ImageDecodeOptions.EnsureWithinLimit"/>，再按补齐到 MCU 之后
/// 分量缓冲区的字节数检查一次（见 <see cref="EnsureWorkingSetWithinLimit"/>），之后才在第一个扫描开始时分配分量缓冲区。
/// 所有缓冲区的大小都只由这两次检查过的帧布局推出。
/// </para>
/// <para>
/// 工作量：每个扫描按它要走过的块数从一个预算里扣（见 <see cref="MaxBlockVisitsPerBlock"/>），扫描头的个数也有上限；
/// 标记段只在扫描用到时才建表。总工作量因此以「输入长度 + 像素数 × 一个小常数」为界。
/// </para>
/// </remarks>
internal sealed class JpegDecoder : IImageDecoder
{
    /// <summary>共享实例（无状态，线程安全）。</summary>
    public static readonly JpegDecoder Instance = new();

    /// <summary>
    /// 分量样本数相对像素上限的倍数：四个全分辨率分量（CMYK 4:4:4）正好是 4 倍。
    /// </summary>
    private const int WorkingSetFactor = 4;

    /// <summary>补齐到 MCU 带来的额外样本的固定余量（小图与非 8 的倍数的尺寸都在这里面）。</summary>
    private const long WorkingSetSlack = 1L << 22;

    /// <summary>顺序模式每个补齐样本占的缓冲区字节：样本平面 1 字节。</summary>
    private const int SequentialBytesPerSample = 1;

    /// <summary>渐进模式每个补齐样本占的缓冲区字节：系数 2 字节（short）加样本平面 1 字节。</summary>
    private const int ProgressiveBytesPerSample = 3;

    /// <summary>
    /// 全部扫描合计最多走过的块数，以「每个块被走过的次数」计：常见编码器的渐进脚本每个块 4-10 次，
    /// 这里给到 32 次。超出预算的扫描整个跳过，图像少一些细化，而不是让一个文件用合法的扫描序列
    /// （每个系数单独一个频带、13 次逐次逼近，每个分量 882 个扫描，每个扫描几十字节的 EOB 游程）
    /// 换来几百倍于像素数的工作量。
    /// </summary>
    private const int MaxBlockVisitsPerBlock = 32;

    /// <summary>
    /// 最多读这么多个扫描头，之后的内容按文件结束处理。任何编码器写出的文件都远不到这个数；
    /// 没有它，每个只有十几字节、被忽略的扫描头仍然要解析与分配。
    /// </summary>
    private const int MaxScanHeaders = 1000;

    /// <summary>未经 IDCT 的分量平面初始化成的样本值：全 0 系数反变换的结果（中灰）。</summary>
    private const byte NeutralSample = 128;

    private JpegDecoder()
    {
    }

    /// <inheritdoc />
    public ImageFormatInfo Format { get; } = new("JPEG", "image/jpeg", ".jpg");

    /// <inheritdoc />
    public bool IsMatch(ReadOnlySpan<byte> header) =>
        header.Length >= 3 && header[0] == JpegMarker.Prefix && header[1] == JpegMarker.Soi && header[2] == JpegMarker.Prefix;

    /// <inheritdoc />
    public ImageInfo Identify(ReadOnlySpan<byte> data, ImageDecodeOptions options)
    {
        Check.NotNull(options);

        var context = new JpegDecodingContext();
        ReadSegments(data, context, options, headerOnly: true, CancellationToken.None);

        var frame = context.Frame ?? throw new InvalidImageContentException("The JPEG file has no frame header.");
        var swap = options.AutoOrient && OrientationTransform.SwapsDimensions(context.Orientation);
        return swap
            ? new ImageInfo(Format, frame.Height, frame.Width)
            : new ImageInfo(Format, frame.Width, frame.Height);
    }

    /// <inheritdoc />
    public RasterImage Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options, CancellationToken cancellationToken)
    {
        Check.NotNull(options);

        var context = new JpegDecodingContext();
        ReadSegments(data, context, options, headerOnly: false, cancellationToken);

        var frame = context.Frame ?? throw new InvalidImageContentException("The JPEG file has no frame header.");
        if (context.DecodedScans == 0)
        {
            throw new InvalidImageContentException("The JPEG file has no image data (no scan).");
        }

        if (frame.IsProgressive)
        {
            TransformCoefficients(frame, cancellationToken);
        }

        var image = JpegColorConverter.ToImage(frame, context.ResolveColorSpace(frame), cancellationToken);
        return options.AutoOrient ? OrientationTransform.Apply(image, context.Orientation, cancellationToken) : image;
    }

    /// <summary>
    /// 逐个读标记段；解码时遇到 SOS 就解那个扫描，只识别时在第一个 SOS 处停下。
    /// </summary>
    /// <remarks>
    /// 文件在某个段的中间结束、或者段长度不合法时停止读取，留给调用方按「有没有帧头、有没有扫描」判断：
    /// 截断发生在扫描之后时，已经解出来的部分照常输出。
    /// </remarks>
    private void ReadSegments(ReadOnlySpan<byte> data, JpegDecodingContext context, ImageDecodeOptions options, bool headerOnly, CancellationToken cancellationToken)
    {
        if (!IsMatch(data))
        {
            throw new UnknownImageFormatException("The bytes are not a JPEG image.");
        }

        var position = 2;
        while (true)
        {
            var markerAt = FindSegmentMarker(data, position);
            if (markerAt < 0)
            {
                return;
            }

            var marker = data[markerAt + 1];
            position = markerAt + 2;

            if (marker == JpegMarker.Eoi)
            {
                return;
            }

            if (JpegMarker.IsStandalone(marker))
            {
                continue;
            }

            if (position + 2 > data.Length)
            {
                return;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(data[position..]);
            if (length < 2 || position + length > data.Length)
            {
                return;
            }

            var segment = data.Slice(position + 2, length - 2);
            var next = position + length;

            if (JpegFrame.IsFrameMarker(marker))
            {
                if (context.Frame is not null)
                {
                    if (context.DecodedScans > 0)
                    {
                        return;
                    }

                    throw new InvalidImageContentException("The JPEG file has two frame headers.");
                }

                var frame = JpegFrame.Parse(marker, segment);
                if (!headerOnly)
                {
                    options.EnsureWithinLimit(frame.Width, frame.Height);
                    EnsureWorkingSetWithinLimit(frame, options);
                }

                context.Frame = frame;
            }
            else
            {
                switch (marker)
                {
                    case JpegMarker.Sos when headerOnly:
                        return;
                    case JpegMarker.Sos:
                        if (++context.ScanHeaders > MaxScanHeaders)
                        {
                            return;
                        }

                        next = DecodeScan(data, next, segment, context, cancellationToken);
                        break;
                    case JpegMarker.Dqt when !headerOnly:
                        context.ReadQuantizationTables(data, position + 2, length - 2);
                        break;
                    case JpegMarker.Dht when !headerOnly:
                        context.ReadHuffmanTables(data, position + 2, length - 2);
                        break;
                    case JpegMarker.Dri:
                        context.ReadRestartInterval(segment);
                        break;
                    case >= JpegMarker.App0 and <= JpegMarker.App15:
                        context.ReadApplicationSegment(marker, segment);
                        break;
                }
            }

            position = next;
        }
    }

    /// <summary>
    /// 从 <paramref name="position"/> 开始找下一个段的标记，返回标记前缀 <c>0xFF</c> 的位置；文件结束时返回 -1。
    /// </summary>
    /// <remarks>
    /// 段与段之间本不该有别的字节，但有些编码器会留下几个；跳过它们，以及标记之前任意多个填充的 <c>0xFF</c>。
    /// 扫描以输入长度为界。
    /// </remarks>
    private static int FindSegmentMarker(ReadOnlySpan<byte> data, int position)
    {
        for (var at = position; at + 1 < data.Length; at++)
        {
            if (data[at] != JpegMarker.Prefix)
            {
                continue;
            }

            var code = data[at + 1];
            if (code != JpegMarker.Prefix && code != JpegMarker.Stuffing)
            {
                return at;
            }
        }

        return -1;
    }

    /// <summary>
    /// 解析扫描头、准备缓冲区并解码一个扫描，返回扫描之后下一个段的位置。
    /// </summary>
    private static int DecodeScan(ReadOnlySpan<byte> data, int start, ReadOnlySpan<byte> header, JpegDecodingContext context, CancellationToken cancellationToken)
    {
        var frame = context.Frame ?? throw new InvalidImageContentException("A JPEG scan appears before the frame header.");
        var scan = JpegScan.Parse(header, frame, context, data);

        if (context.DecodedScans == 0)
        {
            context.RemainingBlockVisits = MaxBlockVisitsPerBlock * frame.PaddedBlocks;
        }

        // 先看预算再记进度：被预算挡下的扫描不应当把它的频带标记成「已经解到这一位」
        var visits = JpegScanDecoder.CountBlockVisits(frame, scan);
        var accepted = visits <= context.RemainingBlockVisits
                       && (frame.IsProgressive ? JpegScanDecoder.AcceptProgression(scan) : AcceptSequential(scan));
        if (!accepted)
        {
            return JpegScanDecoder.FindNextSegment(data, start);
        }

        foreach (var component in scan.Components)
        {
            component.QuantizationTable ??= context.CreateQuantizationTable(data, component.QuantizationTableId)
                                            ?? throw new InvalidImageContentException($"JPEG component {component.Id} uses quantization table {component.QuantizationTableId}, which has not been defined.");
        }

        if (context.DecodedScans == 0)
        {
            AllocateBuffers(frame);
        }

        context.RemainingBlockVisits -= visits;
        context.DecodedScans++;
        return JpegScanDecoder.Decode(data, start, frame, scan, context.RestartInterval, cancellationToken);
    }

    /// <summary>
    /// 顺序模式里每个分量只解一次：已经解过的分量再次出现的扫描整个忽略，让总工作量以像素数为界。
    /// </summary>
    private static bool AcceptSequential(JpegScan scan)
    {
        foreach (var component in scan.Components)
        {
            if (component.SequentialDone)
            {
                return false;
            }
        }

        foreach (var component in scan.Components)
        {
            component.SequentialDone = true;
        }

        return true;
    }

    /// <summary>
    /// 分配分量缓冲区：顺序模式直接分配样本平面（初始化为中灰，没有数据的块就是这个值）；渐进模式分配系数缓冲区。
    /// </summary>
    private static void AllocateBuffers(JpegFrame frame)
    {
        foreach (var component in frame.Components)
        {
            var samples = (int)component.PaddedSamples;
            if (frame.IsProgressive)
            {
                component.Coefficients = new short[samples];
            }
            else
            {
                var plane = GC.AllocateUninitializedArray<byte>(samples);
                plane.AsSpan().Fill(NeutralSample);
                component.Plane = plane;
            }
        }
    }

    /// <summary>
    /// 渐进模式的最后一步：所有扫描结束之后，逐块反量化、反 DCT 成样本平面。
    /// </summary>
    private static void TransformCoefficients(JpegFrame frame, CancellationToken cancellationToken)
    {
        foreach (var component in frame.Components)
        {
            var samples = (int)component.PaddedSamples;
            var plane = GC.AllocateUninitializedArray<byte>(samples);
            component.Plane = plane;

            var quantization = component.QuantizationTable;
            var coefficients = component.Coefficients;
            if (quantization is null || coefficients is null)
            {
                // 没有任何扫描覆盖这个分量：全 0 系数
                plane.AsSpan().Fill(NeutralSample);
                continue;
            }

            var stride = component.PlaneStride;
            for (var row = 0; row < component.BlockRows; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (var column = 0; column < component.BlocksPerLine; column++)
                {
                    var block = coefficients.AsSpan(((row * component.BlocksPerLine) + column) * JpegZigZag.BlockSize, JpegZigZag.BlockSize);
                    var offset = (row * JpegComponent.BlockEdge * stride) + (column * JpegComponent.BlockEdge);
                    JpegIdct.Transform(block, quantization, plane.AsSpan(offset), stride);
                }
            }

            component.Coefficients = null;
        }
    }

    /// <summary>
    /// 按分量缓冲区实际要占的字节数再检查一次上限：样本平面每个补齐样本 1 字节，渐进模式另加每个样本 2 字节的系数。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 只按宽 × 高检查不够：每个分量的缓冲区按 MCU 补齐，而 MCU 最宽可以有 32 个像素。一张声明 1 × 4000 万、
    /// 采样因子全是 4×4 的图，像素数在上限之内，四个分量补齐之后却要 50 多亿个样本，渐进模式再乘 3，
    /// 是几十 KB 的文件换几十 GB 的分配。
    /// </para>
    /// <para>
    /// 预算是同一种模式下合法图片的最坏情形：四个全分辨率分量（CMYK 4:4:4）正好是上限的 4 倍样本，
    /// 再加一个固定余量容纳正常尺寸的补齐；顺序模式每个样本 1 字节，渐进模式 3 字节（系数在所有扫描结束、
    /// 逐个分量变换成平面之前一直占着）。所以默认上限（4000 万像素）下，渐进 CMYK 的缓冲区最多约 480 MB，
    /// 外加 160 MB 的 RGBA 输出：这是一张合法的 4000 万像素渐进 CMYK 图本来就要的内存，任何文件都不能超过它；
    /// 想要更低，就调低 <see cref="ImageDecodeOptions.MaxPixels"/>。单个分量的缓冲区还必须放得进一个数组。
    /// </para>
    /// </remarks>
    private static void EnsureWorkingSetWithinLimit(JpegFrame frame, ImageDecodeOptions options)
    {
        var limit = options.MaxPixels > 0 ? Math.Min(options.MaxPixels, Array.MaxLength) : Array.MaxLength;
        var bytesPerSample = frame.IsProgressive ? ProgressiveBytesPerSample : SequentialBytesPerSample;
        var budget = ((WorkingSetFactor * limit) + WorkingSetSlack) * bytesPerSample;
        var samples = frame.PaddedSamples;

        var fitsArrays = true;
        foreach (var component in frame.Components)
        {
            fitsArrays &= component.PaddedSamples <= Array.MaxLength;
        }

        if (samples * bytesPerSample > budget || !fitsArrays)
        {
            throw new ImageDecodeLimitExceededException(frame.Width, frame.Height, (samples + WorkingSetFactor - 1) / WorkingSetFactor, limit);
        }
    }
}
