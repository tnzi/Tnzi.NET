namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// WebP 解码器（RFC 9649）：简单有损、简单无损、扩展格式（VP8X + ALPH + VP8 / VP8L），动画只取第一帧。
/// </summary>
/// <remarks>
/// <para>
/// ★ 尺寸校验先于分配：扩展格式先对 VP8X 画布做 <see cref="ImageDecodeOptions.EnsureWithinLimit"/>，
/// 再对帧做一次；码流自己的尺寸也在解码前读出并与画布 / 帧矩形比对，不一致即损坏
/// （否则一个声明 1x1 画布的文件可以带着一个 16384x16384 的码流，或者帧被画到画布之外）。
/// </para>
/// <para>
/// 动画的第一帧按它的偏移直接写到一张全透明、画布大小的图上：画布初始全透明，混合与否结果相同
/// （与 libwebp 动画解码器对关键帧的处理一致，包括透明像素保留原 RGB）。ANIM 的背景色只是提示，不使用。
/// </para>
/// <para>
/// ★ WebP 从不做方向校正：EXIF 块不读，不管 <see cref="ImageDecodeOptions.AutoOrient"/> 是什么，
/// 解出的像素与 Identify 报的尺寸都是存储方向。理由是解码结果必须与用户在浏览器里看到的画面一致：
/// Chromium（<c>webp_image_decoder.cc</c>）与 Firefox（<c>nsWebPDecoder.cpp</c>）都不按 WebP 的 EXIF 方向转图，
/// libwebp、ImageMagick 与 Pillow 的解码也不转；只有 Safari 可能会转。这里跟随多数。
/// 遮挡编辑按用户所见的画面框选区域，再落到解码出的像素上，两边方向不一致时无论朝哪个方向错，
/// 被遮住的内容都会有一部分留在结果里，所以「按标记转正」在这里不是更安全的默认值。
/// </para>
/// </remarks>
internal sealed class WebPDecoder : IImageDecoder
{
    /// <summary>共享实例（无状态、线程安全）。</summary>
    public static readonly WebPDecoder Instance = new();

    private static readonly ImageFormatInfo WebPFormat = new("WebP", "image/webp", ".webp");

    private WebPDecoder()
    {
    }

    /// <inheritdoc />
    public ImageFormatInfo Format => WebPFormat;

    /// <inheritdoc />
    public bool IsMatch(ReadOnlySpan<byte> header) => WebPContainer.IsMatch(header);

    /// <inheritdoc />
    public ImageInfo Identify(ReadOnlySpan<byte> data, ImageDecodeOptions options)
    {
        Check.NotNull(options);
        var (width, height) = WebPContainer.ReadSize(data);
        return new ImageInfo(WebPFormat, width, height);
    }

    /// <inheritdoc />
    public RasterImage Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options, CancellationToken cancellationToken)
    {
        Check.NotNull(options);
        var layout = WebPContainer.Parse(data);
        var frame = layout.Frame;

        if (!layout.IsExtended)
        {
            return DecodeFrame(data, frame, options, cancellationToken);
        }

        options.EnsureWithinLimit(layout.CanvasWidth, layout.CanvasHeight);
        var (frameWidth, frameHeight) = ReadBitstreamSize(data, frame.Bitstream);

        if (!layout.IsAnimated)
        {
            if (frameWidth != layout.CanvasWidth || frameHeight != layout.CanvasHeight)
            {
                throw new InvalidImageContentException(
                    $"The WebP canvas is {layout.CanvasWidth}x{layout.CanvasHeight} but its bitstream is {frameWidth}x{frameHeight}.");
            }

            return DecodeFrame(data, frame, options, cancellationToken);
        }

        if ((long)frame.X + frame.Width > layout.CanvasWidth || (long)frame.Y + frame.Height > layout.CanvasHeight)
        {
            throw new InvalidImageContentException("The first WebP animation frame lies outside the canvas.");
        }

        if (frameWidth != frame.Width || frameHeight != frame.Height)
        {
            throw new InvalidImageContentException(
                $"The WebP animation frame is declared {frame.Width}x{frame.Height} but its bitstream is {frameWidth}x{frameHeight}.");
        }

        var decoded = DecodeFrame(data, frame, options, cancellationToken);
        var canvas = new RasterImage(layout.CanvasWidth, layout.CanvasHeight);
        for (var y = 0; y < decoded.Height; y++)
        {
            decoded.GetRowSpan(y).CopyTo(canvas.GetRowSpan(frame.Y + y)[frame.X..]);
        }

        return canvas;
    }

    /// <summary>
    /// 把 alpha 平面写进一张（有损解码出来的）图的 A 通道。
    /// </summary>
    /// <param name="image">帧图像。</param>
    /// <param name="alpha">与帧同尺寸的 alpha 平面。</param>
    internal static void ApplyAlpha(RasterImage image, byte[] alpha)
    {
        var pixels = image.GetPixelSpan();
        if (alpha.Length != pixels.Length)
        {
            throw new InvalidImageContentException("The WebP alpha plane does not match the frame size.");
        }

        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = pixels[i] with { A = alpha[i] };
        }
    }

    /// <summary>
    /// 只读码流头得到帧尺寸。
    /// </summary>
    private static (int Width, int Height) ReadBitstreamSize(ReadOnlySpan<byte> data, WebPChunk bitstream)
    {
        var payload = bitstream.Slice(data);
        if (bitstream.FourCC == WebPFourCC.Vp8L)
        {
            var (width, height, _) = Vp8LDecoder.ReadHeader(payload);
            return (width, height);
        }

        return Vp8Decoder.ReadSize(payload);
    }

    /// <summary>
    /// 解一帧：无损直接解；有损先解 VP8 再套上 ALPH（无损帧带 ALPH 时忽略它，alpha 已经在码流里）。
    /// </summary>
    private static RasterImage DecodeFrame(ReadOnlySpan<byte> data, WebPFrame frame, ImageDecodeOptions options, CancellationToken cancellationToken)
    {
        var payload = frame.Bitstream.Slice(data);
        if (frame.Bitstream.FourCC == WebPFourCC.Vp8L)
        {
            return Vp8LDecoder.Decode(payload, options, cancellationToken);
        }

        var (width, height) = Vp8Decoder.ReadSize(payload);
        options.EnsureWithinLimit(width, height);
        var image = Vp8Decoder.Decode(payload, options, cancellationToken);
        if (image.Width != width || image.Height != height)
        {
            throw new InvalidImageContentException("The WebP lossy frame decoded to a different size than its header declares.");
        }

        if (frame.Alpha is { } alphaChunk)
        {
            ApplyAlpha(image, WebPAlphaDecoder.Decode(alphaChunk.Slice(data), width, height, cancellationToken));
        }

        return image;
    }
}
