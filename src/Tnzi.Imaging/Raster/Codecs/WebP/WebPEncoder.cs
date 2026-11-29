namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// WebP 编码器：输出简单格式的无损文件（<c>RIFF</c> + <c>WEBP</c> + 一个 <c>VP8L</c> 块）。
/// </summary>
/// <remarks>
/// 逐像素无损，包括完全透明像素下的 RGB（不做 libwebp 默认的「透明处 RGB 清零」），解码后与输入逐字节相同。
/// </remarks>
internal static class WebPEncoder
{
    /// <summary>
    /// 编出一个无损 WebP 文件。
    /// </summary>
    /// <param name="image">图像；宽、高都不能超过 16384（VP8L 的 14 位尺寸字段）。</param>
    /// <returns>完整的文件字节。</returns>
    /// <exception cref="ArgumentOutOfRangeException">宽或高超过 16384。</exception>
    public static byte[] EncodeLossless(RasterImage image)
    {
        Check.NotNull(image);
        Check.InRange(image.Width, 1, Vp8LDecoder.MaxDimension);
        Check.InRange(image.Height, 1, Vp8LDecoder.MaxDimension);

        var payload = Vp8LEncoder.Encode(image);
        var padding = payload.Length & 1;
        var file = new byte[WebPContainer.FileHeaderLength + WebPChunkReader.HeaderLength + payload.Length + padding];

        BinaryPrimitives.WriteUInt32LittleEndian(file, WebPFourCC.Riff);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), (uint)(file.Length - 8));
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(8), WebPFourCC.WebP);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(12), WebPFourCC.Vp8L);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(16), (uint)payload.Length);
        payload.CopyTo(file.AsSpan(WebPContainer.FileHeaderLength + WebPChunkReader.HeaderLength));
        return file;
    }
}
