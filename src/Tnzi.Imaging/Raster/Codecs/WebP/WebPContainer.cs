namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// WebP 容器（RIFF）的解析：文件头、简单格式与扩展格式（VP8X、ALPH、动画的第一个 ANMF）。
/// </summary>
/// <remarks>
/// <para>
/// RIFF 头里的长度字段与文件实际长度取小作为块区域的终点：文件末尾多出来的字节忽略；
/// 文件比声明的短也不立刻算错，只有真正需要的块被截断时才算（块长度按剩余字节校验）。
/// </para>
/// <para>
/// 只遍历到需要的块为止（静态图到码流块，动画到第一个 ANMF），之后的元数据块即使损坏也不影响解码。
/// ICCP、EXIF、XMP 与未知块一律跳过：本包输出不带色彩配置与元数据。
/// </para>
/// </remarks>
internal static class WebPContainer
{
    /// <summary>文件头：<c>RIFF</c>、长度、<c>WEBP</c>。</summary>
    public const int FileHeaderLength = 12;

    /// <summary>VP8X 块内容的最小长度：标志 4 字节 + 两个 24 位画布尺寸。</summary>
    private const int Vp8XLength = 10;

    /// <summary>ANMF 块里帧数据之前的字段长度（RFC 9649 第 2.7.1.1 节 Figure 9）。</summary>
    private const int AnimationFrameHeaderLength = 16;

    /// <summary>VP8X 标志：动画（RFC 9649 第 2.7 节 Figure 7）。</summary>
    private const byte AnimationFlag = 0x02;

    /// <summary>RIFF 长度字段至少要容纳 <c>WEBP</c> 与一个块头。</summary>
    private const uint MinimumRiffSize = 4 + WebPChunkReader.HeaderLength;

    /// <summary>文件开头是不是 <c>RIFF....WEBP</c>。</summary>
    public static bool IsMatch(ReadOnlySpan<byte> header) =>
        header.Length >= FileHeaderLength
        && BinaryPrimitives.ReadUInt32LittleEndian(header) == WebPFourCC.Riff
        && BinaryPrimitives.ReadUInt32LittleEndian(header[8..]) == WebPFourCC.WebP;

    /// <summary>
    /// 只读到第一个块，得到画布（或码流）尺寸。
    /// </summary>
    public static (int Width, int Height) ReadSize(ReadOnlySpan<byte> data)
    {
        var reader = OpenChunks(data);
        var first = ReadFirstChunk(ref reader);
        var payload = first.Slice(data);

        return first.FourCC switch
        {
            WebPFourCC.Vp8X => ReadCanvasSize(payload),
            WebPFourCC.Vp8L => DropAlpha(Vp8LDecoder.ReadHeader(payload)),
            WebPFourCC.Vp8 => Vp8Decoder.ReadSize(payload),
            _ => throw UnexpectedFirstChunk(first),
        };
    }

    /// <summary>
    /// 解析容器，找到要解码的那一帧。
    /// </summary>
    /// <exception cref="UnknownImageFormatException">不是 WebP 文件。</exception>
    /// <exception cref="InvalidImageContentException">结构损坏或缺少码流。</exception>
    public static WebPLayout Parse(ReadOnlySpan<byte> data)
    {
        var reader = OpenChunks(data);
        var first = ReadFirstChunk(ref reader);

        if (first.FourCC is WebPFourCC.Vp8 or WebPFourCC.Vp8L)
        {
            return new WebPLayout(false, false, 0, 0, new WebPFrame(first, null, 0, 0, 0, 0));
        }

        if (first.FourCC != WebPFourCC.Vp8X)
        {
            throw UnexpectedFirstChunk(first);
        }

        var payload = first.Slice(data);
        var (canvasWidth, canvasHeight) = ReadCanvasSize(payload);
        var isAnimated = (payload[0] & AnimationFlag) != 0;

        WebPChunk? alpha = null;
        while (reader.TryReadNext(out var chunk))
        {
            if (isAnimated)
            {
                if (chunk.FourCC == WebPFourCC.AnimationFrame)
                {
                    return new WebPLayout(true, true, canvasWidth, canvasHeight, ParseAnimationFrame(data, chunk));
                }

                continue;
            }

            switch (chunk.FourCC)
            {
                case WebPFourCC.Alpha:
                    alpha ??= chunk;
                    break;
                case WebPFourCC.Vp8:
                case WebPFourCC.Vp8L:
                    return new WebPLayout(true, false, canvasWidth, canvasHeight, new WebPFrame(chunk, alpha, 0, 0, 0, 0));
            }
        }

        throw new InvalidImageContentException(isAnimated
            ? "The animated WebP file has no frames."
            : "The WebP file has no image bitstream.");
    }

    /// <summary>
    /// 解析一个 ANMF 块：帧矩形与帧数据里的 ALPH / VP8 / VP8L 子块。
    /// </summary>
    private static WebPFrame ParseAnimationFrame(ReadOnlySpan<byte> data, WebPChunk frame)
    {
        if (frame.Length < AnimationFrameHeaderLength)
        {
            throw new InvalidImageContentException("The WebP animation frame header is truncated.");
        }

        var header = frame.Slice(data);
        var x = 2 * ReadUInt24(header);
        var y = 2 * ReadUInt24(header[3..]);
        var width = 1 + ReadUInt24(header[6..]);
        var height = 1 + ReadUInt24(header[9..]);

        var reader = new WebPChunkReader(data, frame.Offset + AnimationFrameHeaderLength, frame.Offset + frame.Length);
        WebPChunk? alpha = null;
        while (reader.TryReadNext(out var chunk))
        {
            switch (chunk.FourCC)
            {
                case WebPFourCC.Alpha:
                    alpha ??= chunk;
                    break;
                case WebPFourCC.Vp8:
                case WebPFourCC.Vp8L:
                    return new WebPFrame(chunk, alpha, x, y, width, height);
            }
        }

        throw new InvalidImageContentException("The first WebP animation frame has no image bitstream.");
    }

    /// <summary>
    /// 校验文件头并返回块区域的读取器。
    /// </summary>
    private static WebPChunkReader OpenChunks(ReadOnlySpan<byte> data)
    {
        if (!IsMatch(data))
        {
            throw new UnknownImageFormatException("The data is not a WebP file.");
        }

        var riffSize = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (riffSize < MinimumRiffSize)
        {
            throw new InvalidImageContentException($"The WebP RIFF header declares a size of {riffSize} bytes.");
        }

        // 声明的长度从第 8 字节算起；只取文件里真实存在的部分
        var end = (int)Math.Min(8L + riffSize, data.Length);
        return new WebPChunkReader(data, FileHeaderLength, end);
    }

    private static WebPChunk ReadFirstChunk(ref WebPChunkReader reader)
    {
        if (!reader.TryReadNext(out var first))
        {
            throw new InvalidImageContentException("The WebP file has no chunks.");
        }

        return first;
    }

    private static (int Width, int Height) ReadCanvasSize(ReadOnlySpan<byte> vp8X)
    {
        if (vp8X.Length < Vp8XLength)
        {
            throw new InvalidImageContentException("The WebP VP8X chunk is truncated.");
        }

        return (1 + ReadUInt24(vp8X[4..]), 1 + ReadUInt24(vp8X[7..]));
    }

    private static (int Width, int Height) DropAlpha((int Width, int Height, bool AlphaIsUsed) header) => (header.Width, header.Height);

    private static int ReadUInt24(ReadOnlySpan<byte> bytes) => bytes[0] | (bytes[1] << 8) | (bytes[2] << 16);

    private static InvalidImageContentException UnexpectedFirstChunk(WebPChunk chunk) =>
        new($"The WebP file starts with a '{WebPFourCC.ToText(chunk.FourCC)}' chunk instead of VP8, VP8L or VP8X.");
}
