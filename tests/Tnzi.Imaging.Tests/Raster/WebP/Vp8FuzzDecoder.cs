using Tnzi.Imaging.Raster.Codecs;
using Tnzi.Imaging.Raster.Codecs.WebP;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 只给模糊测试用的 <see cref="IImageDecoder"/> 适配：取出 VP8 块交给 <see cref="Vp8Decoder"/>，什么异常都不接。
/// </summary>
/// <remarks>
/// 这样 <see cref="DecoderFuzz"/> 的变异既落在 RIFF 块头上，也落在 VP8 数据里；
/// VP8 解码器漏出来的任何运行时异常都会原样到达断言。
/// </remarks>
internal sealed class Vp8FuzzDecoder : IImageDecoder
{
    public ImageFormatInfo Format { get; } = new("WebP (VP8 test adapter)", "image/webp", ".webp");

    public bool IsMatch(ReadOnlySpan<byte> header) => Vp8TestFiles.IsWebP(header);

    public ImageInfo Identify(ReadOnlySpan<byte> data, ImageDecodeOptions options)
    {
        var (width, height) = Vp8Decoder.ReadSize(Vp8TestFiles.ExtractPayload(data));
        return new ImageInfo(Format, width, height);
    }

    public RasterImage Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options, CancellationToken cancellationToken) =>
        Vp8Decoder.Decode(Vp8TestFiles.ExtractPayload(data), options, cancellationToken);
}
