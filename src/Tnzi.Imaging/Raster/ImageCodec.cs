using Tnzi.Imaging.Raster.Codecs;
using Tnzi.Imaging.Raster.Codecs.Jpeg;
using Tnzi.Imaging.Raster.Codecs.Png;
using Tnzi.Imaging.Raster.Codecs.WebP;

namespace Tnzi.Imaging.Raster;

/// <summary>
/// 图片编解码的入口：认格式、读尺寸、解码。
/// </summary>
/// <remarks>
/// <para>
/// 支持的格式见 <see cref="ImageCodecRegistry"/>；格式按<b>内容</b>（文件签名）判定，从不看扩展名。
/// </para>
/// <para>
/// 解码只取第一帧（页），尺寸在分配像素之前按 <see cref="ImageDecodeOptions.MaxPixels"/> 判定。
/// 处理外来图片（上传、扫描回传）的代码应当走 <see cref="Services.ImageDecodeGuard"/>，
/// 它把模块配置的上限带进来；这里的默认上限是 <see cref="ImageDecodeOptions.DefaultMaxPixels"/>。
/// </para>
/// </remarks>
[ExperimentalApi(Reason = "The in-house raster engine is new; its surface may still grow and change as formats and operations are added")]
public static class ImageCodec
{
    /// <summary>PNG 的默认压缩级别。</summary>
    public const int DefaultPngCompressionLevel = 6;

    /// <summary>JPEG 的默认质量。</summary>
    public const int DefaultJpegQuality = 75;

    /// <summary>
    /// 按文件签名认格式；认不出返回 null。
    /// </summary>
    /// <param name="data">文件开头（至少十几个字节才认得出 WebP）。</param>
    public static ImageFormatInfo? DetectFormat(ReadOnlySpan<byte> data) => ImageCodecRegistry.Find(data)?.Format;

    /// <summary>
    /// 只读文件头，得到格式与尺寸（方向校正之后的）。
    /// </summary>
    /// <param name="data">整份文件。</param>
    /// <param name="options">解码选项；为 null 时用默认值。</param>
    /// <exception cref="UnknownImageFormatException">认不出格式或不支持的变体。</exception>
    /// <exception cref="InvalidImageContentException">文件头损坏。</exception>
    public static ImageInfo Identify(ReadOnlySpan<byte> data, ImageDecodeOptions? options = null)
    {
        var decoder = FindDecoder(data);
        try
        {
            return decoder.Identify(data, options ?? ImageDecodeOptions.Default);
        }
        catch (Exception ex) when (IsDecoderFault(ex))
        {
            throw Corrupt(decoder, ex);
        }
    }

    /// <summary>
    /// 解码第一帧（页）。
    /// </summary>
    /// <param name="data">整份文件。</param>
    /// <param name="options">解码选项；为 null 时用默认值。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <exception cref="UnknownImageFormatException">认不出格式或不支持的变体。</exception>
    /// <exception cref="InvalidImageContentException">内容损坏。</exception>
    /// <exception cref="ImageDecodeLimitExceededException">像素数超过上限。</exception>
    public static RasterImage Decode(ReadOnlySpan<byte> data, ImageDecodeOptions? options = null, CancellationToken cancellationToken = default)
    {
        var decoder = FindDecoder(data);
        try
        {
            return decoder.Decode(data, options ?? ImageDecodeOptions.Default, cancellationToken);
        }
        catch (Exception ex) when (IsDecoderFault(ex))
        {
            throw Corrupt(decoder, ex);
        }
    }

    /// <summary>
    /// 编码成 PNG（8 位；全不透明时写 RGB，否则 RGBA）。
    /// </summary>
    /// <param name="image">图片。</param>
    /// <param name="compressionLevel">zlib 压缩级别 0-9；0 为不压缩，默认 6。</param>
    public static byte[] EncodePng(RasterImage image, int compressionLevel = DefaultPngCompressionLevel)
    {
        Check.NotNull(image);
        Check.InRange(compressionLevel, 0, 9);

        return PngEncoder.Encode(image, compressionLevel);
    }

    /// <summary>
    /// 编码成基线 JPEG（YCbCr；质量低于 90 时色度 4:2:0 抽样，否则 4:4:4）。
    /// </summary>
    /// <param name="image">图片。JPEG 没有透明通道：半透明像素先叠在白底上。</param>
    /// <param name="quality">质量 1-100，默认 75。</param>
    public static byte[] EncodeJpeg(RasterImage image, int quality = DefaultJpegQuality)
    {
        Check.NotNull(image);
        Check.InRange(quality, 1, 100);

        return JpegEncoder.Encode(image, quality);
    }

    /// <summary>
    /// 编码成无损 WebP（VP8L）。像素逐个保留，透明通道照常保留。
    /// </summary>
    /// <param name="image">图片。</param>
    public static byte[] EncodeWebPLossless(RasterImage image)
    {
        Check.NotNull(image);

        return WebPEncoder.EncodeLossless(image);
    }

    private static IImageDecoder FindDecoder(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            throw new UnknownImageFormatException("The image is empty.");
        }

        return ImageCodecRegistry.Find(data)
               ?? throw new UnknownImageFormatException("The bytes are not an image in a supported format (JPEG, PNG, GIF, BMP, WebP or TIFF).");
    }

    /// <summary>
    /// 第二道防线：解码器只该以契约里的异常失败，漏出来的其它异常在这里变成「内容损坏」。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 这不是放过解码器缺陷的理由：编解码器的模糊测试直接调用解码器本身，断言它从不抛出这些异常。
    /// 这里兜底是因为一张恶意图片撞到一个尚未发现的缺陷时，后果应当是一次被拒绝的请求，而不是一条 500。
    /// </para>
    /// <para>
    /// 按排除法判定：契约里的异常（格式、像素上限）与取消原样抛出，<see cref="OutOfMemoryException"/> 也原样抛出
    /// （那是进程的状态，不是这张图的性质）；其余一律视为解码器缺陷。解码器只读内存里的字节，
    /// 所以 <see cref="IOException"/> 只可能来自解压流（zlib 头要求预置字典时 .NET 抛的 <c>ZLibException</c> 就派生自它）。
    /// </para>
    /// </remarks>
    private static bool IsDecoderFault(Exception ex) =>
        ex is not (ImageFormatException
            or ImageDecodeLimitExceededException
            or OperationCanceledException
            or OutOfMemoryException);

    private static InvalidImageContentException Corrupt(IImageDecoder decoder, Exception inner) =>
        new($"The {decoder.Format.FormatName} image is corrupt.", inner);
}
