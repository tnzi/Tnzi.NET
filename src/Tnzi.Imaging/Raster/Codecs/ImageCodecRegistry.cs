using Tnzi.Imaging.Raster.Codecs.Bmp;
using Tnzi.Imaging.Raster.Codecs.Gif;
using Tnzi.Imaging.Raster.Codecs.Jpeg;
using Tnzi.Imaging.Raster.Codecs.Png;
using Tnzi.Imaging.Raster.Codecs.Tiff;
using Tnzi.Imaging.Raster.Codecs.WebP;

namespace Tnzi.Imaging.Raster.Codecs;

/// <summary>
/// 本包认得的全部解码器，按签名挑出对应的那一个。
/// </summary>
/// <remarks>
/// 新增一种格式 = 实现 <see cref="IImageDecoder"/> 并在 <see cref="Decoders"/> 里登记一行。
/// 签名互不重叠，所以顺序不影响结果。
/// </remarks>
internal static class ImageCodecRegistry
{
    /// <summary>判定签名需要的最多字节数（WebP 的 <c>RIFF....WEBP</c> 要 12 个）。</summary>
    public const int HeaderLength = 16;

    /// <summary>已登记的解码器。</summary>
    public static IReadOnlyList<IImageDecoder> Decoders { get; } =
    [
        PngDecoder.Instance,
        BmpDecoder.Instance,
        GifDecoder.Instance,
        WebPDecoder.Instance,
        TiffDecoder.Instance,
        JpegDecoder.Instance,
    ];

    /// <summary>
    /// 按文件开头的签名找解码器；认不出返回 null。
    /// </summary>
    public static IImageDecoder? Find(ReadOnlySpan<byte> data)
    {
        var header = data.Length > HeaderLength ? data[..HeaderLength] : data;
        foreach (var decoder in Decoders)
        {
            if (decoder.IsMatch(header))
            {
                return decoder;
            }
        }

        return null;
    }
}
