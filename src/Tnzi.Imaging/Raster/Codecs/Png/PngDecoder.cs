using System.IO.Compression;

namespace Tnzi.Imaging.Raster.Codecs.Png;

/// <summary>
/// PNG 解码器（W3C PNG 规范第三版 / ISO 15948）：五种颜色类型与各自合法的位深、PLTE、tRNS、Adam7 隔行、多个 IDAT、APNG 的第一帧。
/// </summary>
/// <remarks>
/// <para>
/// 解出的应当是用户在浏览器里看到的那一帧（遮挡编辑按浏览器里的画面框选坐标）：
/// </para>
/// <list type="bullet">
/// <item>普通 PNG 与「IDAT 就是第一帧」的 APNG（fcTL 出现在 IDAT 之前）解 IDAT。</item>
/// <item>IDAT 之前有 acTL、却没有 fcTL 的 APNG，IDAT 是不参与动画的默认图像，浏览器从不显示它；
/// 这时解第一个动画帧（IDAT 之后的第一个 fcTL 与跟着它的 fdAT），按 fcTL 的位置放在 IHDR 尺寸的透明画布上。
/// 第一帧之前画布是全透明的，所以 fcTL 的混合方式对结果没有影响。fdAT 的序号不校验，它们按文件顺序拼接。</item>
/// <item>IDAT 之前的 eXIf 给出的方向在 <see cref="ImageDecodeOptions.AutoOrient"/> 为真时落到像素上（APNG 也一样），
/// <see cref="Identify"/> 报告转正之后的宽高。依据：Chromium 的 PNG 解码（Skia 的 <c>SkPngRustCodec</c>，
/// <c>GetEncodedOrigin</c> 读 eXIf，Blink 的 <c>SkiaImageDecoderBase</c> 把它作为图像方向）对 IDAT 之前的 eXIf 转正显示，
/// 对 IDAT 之后的、CRC 不符的、带 <c>"Exif\0\0"</c> 前缀的不转，Chromium 156 实测如此；Firefox（<c>nsPNGDecoder::info_callback</c>）
/// 同样读 IDAT 之前的 eXIf，但对动画 PNG 不转。按 Chromium 处理。</item>
/// <item>gAMA、cHRM、sRGB、iCCP 与文本块是辅助块，一律跳过。</item>
/// </list>
/// <para>
/// 与 libpng 和浏览器一样宽容的地方：非索引图的 PLTE 只是建议调色板，长度不对、位置不对、灰度图里出现都直接忽略；
/// 索引图的 PLTE 比位深能寻址的项数多时截掉多余的项；图像数据完整而缺 IEND（或最后一个辅助块被截断）时照常解码。
/// 仍然拒绝：索引图没有 PLTE、PLTE 重复或在 IDAT 之后、长度不是 3 的倍数或超过 256 项。
/// </para>
/// <para>
/// 安全上的几条硬约束（每条都对应一类真实的攻击）：
/// </para>
/// <list type="bullet">
/// <item>尺寸在 IHDR 里读到就过 <see cref="ImageDecodeOptions.EnsureWithinLimit"/>，之后才分配任何与尺寸成正比的内存：
/// 几十个字节的文件就能声明 50000×50000。</item>
/// <item>分配像素之前先确认要解的那一帧的压缩数据<b>可能</b>装得下它的扫描行：deflate 的压缩比不超过 1032:1，
/// 拼接后的数据长度乘以 1032 还不够各遍扫描行的总字节数，就一定是截断，直接拒绝。
/// 否则一个 69 字节的文件声明 40000000×1 的 16 位 RGBA，要先分配几百 MB 才发现数据不够。
/// 这条检查约束的是<b>帧</b>，不是画布：隐藏默认图像的 APNG 解的是第一个动画帧，画布仍按 IHDR 的尺寸分配，
/// 小帧落在大画布上是合法的（GIF 也是这个形状），所以一个一百多字节的 APNG 可以换来一张满像素上限的透明画布。
/// 此时内存只受 <see cref="ImageDecodeOptions.EnsureWithinLimit"/> 约束，与普通 PNG、GIF 的上限相同。
/// 不顺便检查不显示的默认图像（IDAT）：浏览器从不解它，它截断了浏览器照样显示第一帧，按它拒绝会拒掉浏览器能显示的文件，
/// 而且挡不住什么：一个数据完整、一百多 KB 的普通 PNG 同样能换来满上限的画布。</item>
/// <item>一行扫描行（不含滤波字节）最多 64 MiB：两个行缓冲区与它成正比，而极扁的图（高度 1）里它们比像素缓冲区本身还大，
/// 像素上限管不到它们。超过的以 <see cref="ImageDecodeLimitExceededException"/> 拒绝，消息说明是行宽超限（<c>Limit</c> 为 null，不冒充像素上限）。</item>
/// <item>IHDR 必须是第一个块且只能有一个：第二个 IHDR 可以在解析中途换掉尺寸，让已经按旧尺寸分配的缓冲区与新的行长对不上
/// （ImageSharp 3.2.0 回补的「重复 IHDR」）。</item>
/// <item>解压时只读<b>恰好</b>需要的字节数（各遍 行数 ×（1 + 行字节数）之和），一个字节都不多读：
/// 解压炸弹（几 KB 的 IDAT 解出几 GB）在需要的那么多字节之后就不再被解压；
/// 少于需要的字节数则是截断，按损坏处理。整个解压结果从不整块放进内存，只有两行缓冲区。</item>
/// <item>行字节数按 long 计算（「扫描行长度溢出」）；APNG 帧必须完全落在画布内。</item>
/// </list>
/// </remarks>
internal sealed class PngDecoder : IImageDecoder
{
    /// <summary>共享实例（无状态，可并发使用）。</summary>
    public static readonly PngDecoder Instance = new();

    /// <summary>PNG 签名的长度（第 5.2 节）。</summary>
    private const int SignatureLength = 8;

    /// <summary>调色板一项是 3 个字节（第 11.2.3 节）。</summary>
    private const int PaletteEntryLength = 3;

    /// <summary>调色板最多 256 项（第 11.2.3 节）。</summary>
    private const int MaxPaletteEntries = 256;

    /// <summary>
    /// deflate 的最大压缩比：动态哈夫曼下一个长度 258、距离 1 的匹配最少占 2 位，即 258 字节 / 0.25 字节 = 1032。
    /// </summary>
    private const long MaxDeflateRatio = 1032;

    /// <summary>一行扫描行的字节数上限（64 MiB），见类说明。</summary>
    private const long MaxRowBytes = 64L * 1024 * 1024;

    /// <summary>fdAT 数据前的序号字段长度。</summary>
    private const int SequenceNumberLength = 4;

    /// <summary>acTL 数据的长度：帧数与循环次数各 4 字节。</summary>
    private const int AnimationControlLength = 8;

    private PngDecoder()
    {
    }

    /// <inheritdoc />
    public ImageFormatInfo Format { get; } = new("PNG", "image/png", ".png");

    /// <summary>PNG 签名：0x89 'P' 'N' 'G' CR LF 0x1A LF（第 5.2 节），用来识别被文本模式传输改坏的文件。</summary>
    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <inheritdoc />
    public bool IsMatch(ReadOnlySpan<byte> header) => header.StartsWith(Signature);

    /// <inheritdoc />
    /// <remarks>
    /// 读签名、IHDR 与 IDAT 之前的块（找 eXIf），不读图像数据。方向 5-8 交换宽高，与 <see cref="Decode"/> 的结果一致。
    /// </remarks>
    public ImageInfo Identify(ReadOnlySpan<byte> data, ImageDecodeOptions options)
    {
        Check.NotNull(options);

        var header = ReadHeader(data, out var reader);
        var orientation = options.AutoOrient ? ReadOrientation(ref reader) : OrientationTransform.Normal;
        return OrientationTransform.SwapsDimensions(orientation)
            ? new ImageInfo(Format, header.Height, header.Width)
            : new ImageInfo(Format, header.Width, header.Height);
    }

    /// <inheritdoc />
    public RasterImage Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options, CancellationToken cancellationToken)
    {
        Check.NotNull(options);

        var header = ReadHeader(data, out var reader);
        options.EnsureWithinLimit(header.Width, header.Height);

        // 方向与 Identify 用同一段代码、同一条停止规则来找；放在 ReadChunks 之后，损坏的文件先按块序列的规则报错。
        var orientationReader = reader;
        var chunks = ReadChunks(ref reader, header);
        var orientation = options.AutoOrient ? ReadOrientation(ref orientationReader) : OrientationTransform.Normal;
        var region = chunks.Region;
        var frame = header with { Width = region.Width, Height = region.Height };

        var rowBytes = frame.RowBytes(frame.Width);
        if (rowBytes > MaxRowBytes)
        {
            throw new ImageDecodeLimitExceededException(
                header.Width,
                header.Height,
                $"The image is {header.Width}x{header.Height}; one row of it is {rowBytes} bytes, above the {MaxRowBytes}-byte PNG row limit.");
        }

        var required = ScanlineBytes(frame);
        if (chunks.ImageData.Length * MaxDeflateRatio < required)
        {
            throw new InvalidImageContentException($"The PNG image data is {chunks.ImageData.Length} compressed bytes, too few to hold the {required} bytes of scanlines the image needs.");
        }

        var converter = PngRowConverter.Create(header, chunks.Palette, chunks.Transparency);
        var pixels = new Rgba32[(long)header.Width * header.Height];
        DecodeFrame(frame, converter, chunks.ImageData, (int)rowBytes, pixels, header.Width, region, cancellationToken);
        var image = new RasterImage(header.Width, header.Height, pixels);
        return options.AutoOrient ? OrientationTransform.Apply(image, orientation, cancellationToken) : image;
    }

    /// <summary>
    /// 只走第一个 IDAT 之前的块，取第一个 eXIf 的方向（<see cref="Identify"/> 与 <see cref="Decode"/> 共用；
    /// 不复制、不解压任何数据）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 唯一的停止规则是「到第一个 IDAT 为止」（规范第三版第 11.3.6.1 节；Chromium 只认 IDAT 之前的 eXIf）。
    /// 两条路径若各有一套规则，同一个文件 Identify 报的宽高与 Decode 解出来的就可能不一样，
    /// 按 Identify 的结果预先算好的坐标落到解码后的图上就会错位。
    /// </para>
    /// <para>
    /// IDAT 之前的 fdAT 不参与判断，与其他块一样跳过：Chromium（Rust png crate）遇到它整个文件解码失败（Chromium 156 实测，有没有 eXIf 都一样），没有画面可以对齐；
    /// libpng 的 APNG 补丁（Firefox）把它当作错位的块忽略，其后的 eXIf 照样生效，这里与之一致。
    /// </para>
    /// <para>每次 <see cref="PngChunkReader.Next"/> 至少前进 12 个字节，循环次数不超过输入长度的十二分之一。</para>
    /// </remarks>
    private static int ReadOrientation(ref PngChunkReader reader)
    {
        while (reader.HasCompleteChunk())
        {
            var chunk = reader.Next();
            if (chunk.Type is PngChunkType.Data or PngChunkType.End)
            {
                break;
            }

            if (chunk.Type == PngChunkType.Exif)
            {
                return OrientationOf(chunk);
            }
        }

        return OrientationTransform.Normal;
    }

    /// <summary>
    /// 一个 eXIf 块的方向。CRC 不符、数据以 <c>"Exif\0\0"</c> 开头（PNG 的 eXIf 不带这个前缀，Chromium 对带前缀的不转）、
    /// 方向读不出来都按 1。
    /// </summary>
    private static int OrientationOf(PngChunk chunk) =>
        chunk.CrcMatches() && !chunk.Data.StartsWith(ExifOrientationReader.ExifPrefix)
            ? ExifOrientationReader.Read(chunk.Data)
            : OrientationTransform.Normal;

    /// <summary>
    /// 一帧全部扫描行（每行含 1 个滤波类型字节）解压后的总字节数；隔行图按七遍分别计算，空遍不计。
    /// </summary>
    private static long ScanlineBytes(PngHeader frame)
    {
        long total = 0;
        var passes = frame.Interlaced ? PngInterlace.Adam7Passes : 1;
        for (var pass = 0; pass < passes; pass++)
        {
            var (_, _, _, _, passWidth, passHeight) = PngInterlace.Pass(pass, frame.Interlaced, frame.Width, frame.Height);
            if (passWidth > 0 && passHeight > 0)
            {
                total += passHeight * (1 + frame.RowBytes(passWidth));
            }
        }

        return total;
    }

    /// <summary>
    /// 确认签名，读出第一个块并要求它是 IHDR。
    /// </summary>
    private static PngHeader ReadHeader(ReadOnlySpan<byte> data, out PngChunkReader reader)
    {
        if (!data.StartsWith(Signature))
        {
            throw new UnknownImageFormatException("The data does not start with the PNG signature.");
        }

        reader = new PngChunkReader(data, SignatureLength);
        var first = reader.Next();
        if (first.Type != PngChunkType.Header)
        {
            throw new InvalidImageContentException("The first PNG chunk is not IHDR.");
        }

        return PngHeader.Parse(first.Data);
    }

    /// <summary>
    /// 走完 IHDR 之后到 IEND 的所有块：校验 PLTE 与 IDAT 的位置规则，收集 PLTE、tRNS，以及要解的那一帧的 zlib 数据
    /// （eXIf 不在这里读，见 <see cref="ReadOrientation"/>）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 循环没有显式计数：<see cref="PngChunkReader.Next"/> 每次至少前进 12 个字节，到末尾就抛异常（IDAT 开始之前）
    /// 或由 <see cref="PngChunkReader.HasCompleteChunk"/> 结束循环（IDAT 开始之后），所以遍历次数不超过输入长度的十二分之一。
    /// </para>
    /// <para>
    /// zlib 数据复制到一块内存里交给解压流：总长不超过输入本身，而输入的大小由上传限制约束。
    /// 动画帧要用到的 acTL、fcTL、fdAT 是辅助块，读取时检查它们的 CRC：fcTL 与 fdAT 的 CRC 不符即损坏，
    /// acTL 的 CRC 不符则当作不是动画（按辅助块的惯例丢弃它）。
    /// </para>
    /// </remarks>
    private static PngImageChunks ReadChunks(ref PngChunkReader reader, PngHeader header)
    {
        ReadOnlySpan<byte> palette = default;
        ReadOnlySpan<byte> transparency = default;

        var indexed = header.ColorType == PngColorType.Indexed;
        var sawPalette = false;
        var sawTransparency = false;
        var dataStarted = false;
        var dataEnded = false;
        var imageData = new MemoryStream();

        // APNG：动画（IDAT 之前有 acTL），IDAT 是否第一帧（IDAT 之前有 fcTL），第一个动画帧的位置与数据
        var animated = false;
        var defaultImageIsFrame = false;
        PngFrameRegion? firstFrame = null;
        var collectingFrame = false;
        MemoryStream? frameData = null;

        while (!dataStarted || reader.HasCompleteChunk())
        {
            var chunk = reader.Next();
            dataEnded |= dataStarted && chunk.Type != PngChunkType.Data;

            if (chunk.Type == PngChunkType.End)
            {
                if (!chunk.Data.IsEmpty)
                {
                    throw new InvalidImageContentException("The PNG IEND chunk is not empty.");
                }

                break;
            }

            switch (chunk.Type)
            {
                case PngChunkType.Header:
                    throw new InvalidImageContentException("The PNG file contains more than one IHDR chunk.");

                case PngChunkType.Palette when indexed:
                    palette = ValidatePalette(chunk.Data, header, sawPalette, dataStarted);
                    sawPalette = true;
                    break;

                case PngChunkType.Palette:
                    // 非索引图的 PLTE 只是建议调色板，解码用不到；内容或位置不对都与像素无关，忽略
                    break;

                case PngChunkType.Transparency:
                    // 规范要求 tRNS 在 PLTE 之后、IDAT 之前且只出现一次；违反时按辅助块的惯例忽略它，而不是拒绝整张图。
                    var inPlace = !dataStarted && (!indexed || sawPalette);
                    if (inPlace && !sawTransparency)
                    {
                        transparency = chunk.Data;
                    }

                    sawTransparency = true;
                    break;

                case PngChunkType.Data:
                    if (dataEnded)
                    {
                        throw new InvalidImageContentException("The PNG IDAT chunks are not consecutive.");
                    }

                    dataStarted = true;
                    imageData.Write(chunk.Data);
                    break;

                case PngChunkType.AnimationControl:
                    animated |= !dataStarted && chunk.Data.Length == AnimationControlLength && chunk.CrcMatches()
                                && BinaryPrimitives.ReadUInt32BigEndian(chunk.Data) > 0;
                    break;

                case PngChunkType.FrameControl when !dataStarted:
                    defaultImageIsFrame = true;
                    break;

                case PngChunkType.FrameControl when animated && !defaultImageIsFrame:
                    // 第一个 fcTL 开始第一帧，下一个 fcTL 结束它；之后的帧不解析
                    collectingFrame = firstFrame is null;
                    if (collectingFrame)
                    {
                        EnsureCrc(chunk);
                        firstFrame = PngFrameRegion.Parse(chunk.Data, header);
                    }

                    break;

                case PngChunkType.FrameData when collectingFrame:
                    EnsureCrc(chunk);
                    if (chunk.Data.Length < SequenceNumberLength)
                    {
                        throw new InvalidImageContentException("An APNG fdAT chunk is too short to hold its sequence number.");
                    }

                    frameData ??= new MemoryStream();
                    frameData.Write(chunk.Data[SequenceNumberLength..]);
                    break;

                default:
                    if (PngChunkType.IsCritical(chunk.Type))
                    {
                        throw new UnknownImageFormatException($"The PNG file contains the unknown critical chunk {PngChunkType.ToText(chunk.Type)}.");
                    }

                    break;
            }
        }

        if (!dataStarted)
        {
            throw new InvalidImageContentException("The PNG file has no IDAT chunk.");
        }

        if (indexed && !sawPalette)
        {
            throw new InvalidImageContentException("The indexed-color PNG image has no PLTE chunk.");
        }

        var region = PngFrameRegion.Whole(header);
        if (animated && !defaultImageIsFrame)
        {
            if (firstFrame is null || frameData is null)
            {
                throw new InvalidImageContentException("The animated PNG hides its default image but has no first animation frame.");
            }

            imageData.Dispose();
            imageData = frameData;
            region = firstFrame.Value;
        }

        imageData.Position = 0;
        return new PngImageChunks
        {
            Palette = palette,
            Transparency = transparency,
            Region = region,
            ImageData = imageData
        };
    }

    /// <summary>用到内容的辅助块（fcTL、fdAT）CRC 不符即损坏：它们决定解出来的是哪些像素。</summary>
    private static void EnsureCrc(PngChunk chunk)
    {
        if (!chunk.CrcMatches())
        {
            throw new InvalidImageContentException($"The CRC of the PNG {PngChunkType.ToText(chunk.Type)} chunk does not match its contents.");
        }
    }

    /// <summary>
    /// 索引图 PLTE 的规则（第 11.2.3 节）：只出现一次、在 IDAT 之前、长度是 3 的倍数、1 到 256 项。
    /// 多于 2^位深 的项永远不会被索引到，截掉而不是拒绝（libpng 与浏览器的做法）。
    /// </summary>
    /// <returns>截断后的调色板数据。</returns>
    private static ReadOnlySpan<byte> ValidatePalette(ReadOnlySpan<byte> data, PngHeader header, bool sawPalette, bool afterData)
    {
        if (sawPalette)
        {
            throw new InvalidImageContentException("The PNG file contains more than one PLTE chunk.");
        }

        if (afterData)
        {
            throw new InvalidImageContentException("The PNG PLTE chunk comes after the image data.");
        }

        var entries = data.Length / PaletteEntryLength;
        if (data.Length % PaletteEntryLength != 0 || entries is 0 or > MaxPaletteEntries)
        {
            throw new InvalidImageContentException($"The PNG PLTE chunk is {data.Length} bytes long, which is not 1 to 256 three-byte entries.");
        }

        var addressable = 1 << header.BitDepth;
        return entries > addressable ? data[..(addressable * PaletteEntryLength)] : data;
    }

    /// <summary>
    /// 逐行解压、还原滤波、换算颜色，写进画布上帧所在的区域。
    /// </summary>
    /// <param name="frame">帧的图像头（宽高是帧的宽高，其余字段与 IHDR 相同）。</param>
    /// <param name="converter">颜色换算。</param>
    /// <param name="compressed">帧的 zlib 数据；方法结束时释放。</param>
    /// <param name="maxRowBytes">帧宽下一行的字节数（已确认不超过 <see cref="MaxRowBytes"/>）。</param>
    /// <param name="canvas">画布像素（全透明），按行排列。</param>
    /// <param name="canvasWidth">画布宽。</param>
    /// <param name="region">帧在画布上的位置（已确认完全落在画布内）。</param>
    /// <param name="cancellationToken">取消令牌，每行检查一次。</param>
    private static void DecodeFrame(PngHeader frame, PngRowConverter converter, MemoryStream compressed, int maxRowBytes, Rgba32[] canvas, int canvasWidth, PngFrameRegion region, CancellationToken cancellationToken)
    {
        var width = frame.Width;
        var current = new byte[maxRowBytes + 1];
        var previous = new byte[maxRowBytes + 1];
        var passRow = frame.Interlaced ? new Rgba32[width] : [];
        var passes = frame.Interlaced ? PngInterlace.Adam7Passes : 1;
        var filterStride = frame.FilterStride;

        using var zlib = new ZLibStream(compressed, CompressionMode.Decompress);
        try
        {
            for (var pass = 0; pass < passes; pass++)
            {
                var (x0, y0, dx, dy, passWidth, passHeight) = PngInterlace.Pass(pass, frame.Interlaced, width, frame.Height);
                if (passWidth == 0 || passHeight == 0)
                {
                    continue;
                }

                var rowBytes = (int)frame.RowBytes(passWidth);
                previous.AsSpan().Clear();

                for (var y = 0; y < passHeight; y++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var line = current.AsSpan(0, rowBytes + 1);
                    ReadExactly(zlib, line);
                    var row = line[1..];
                    PngFilter.Unfilter(line[0], row, previous.AsSpan(1, rowBytes), filterStride);

                    var target = canvas.AsSpan(((region.Y + y0 + (y * dy)) * canvasWidth) + region.X, width);
                    if (dx == 1)
                    {
                        converter.Convert(row, target);
                    }
                    else
                    {
                        var converted = passRow.AsSpan(0, passWidth);
                        converter.Convert(row, converted);
                        for (var i = 0; i < converted.Length; i++)
                        {
                            target[x0 + (i * dx)] = converted[i];
                        }
                    }

                    (current, previous) = (previous, current);
                }
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            // 损坏的 deflate 数据报 InvalidDataException；zlib 头里要求预置字典（FDICT）之类的情况由底层库报成 IOException 的子类
            throw new InvalidImageContentException("The PNG image data is not a valid zlib stream.", ex);
        }
    }

    /// <summary>
    /// 从解压流里读满 <paramref name="buffer"/>，不多读；读不满说明压缩数据提前结束。
    /// </summary>
    private static void ReadExactly(ZLibStream zlib, Span<byte> buffer)
    {
        var read = zlib.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        if (read < buffer.Length)
        {
            throw new InvalidImageContentException("The PNG image data ends before every scanline has been decoded.");
        }
    }
}
