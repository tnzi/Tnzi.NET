namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// TIFF 解码器（TIFF 6.0 经典格式，只解第一页）。
/// </summary>
/// <remarks>
/// <para>
/// 支持：位深 1/2/4/8/16（所有样本相同）；白为 0 / 黑为 0 的灰度、RGB、调色板、8 位 CMYK；
/// 预乘与非预乘 alpha；样本交错与分平面存储；条带与分块；FillOrder 1 与 2；
/// 不压缩、CCITT 改进霍夫曼 / T.4（一维与二维）/ T.6、LZW、Deflate、PackBits；水平差分预测器。
/// 输出一律是 8 位 RGBA，灰度与二值图展开成 R = G = B。
/// </para>
/// <para>
/// 不支持（<see cref="UnknownImageFormatException"/>）：BigTIFF、JPEG 压缩、旧式 LZW、浮点 / 有符号样本、
/// 浮点预测器、YCbCr / CIELab 等颜色模型、CCITT 非压缩模式、样本位深各不相同的图。
/// </para>
/// <para>
/// 只读第一个 IFD：多页传真件只解第一页，SubIFD 与后续页一概不看。
/// 解析与校验见 <see cref="TiffDirectory"/> 与 <see cref="TiffImageLayout"/>，
/// 传真解码的边界检查见 <see cref="CcittDecoder"/>。
/// </para>
/// <para>无状态：每次解码的工作缓冲区都在调用内新建，单例可以被并发调用。</para>
/// </remarks>
internal sealed class TiffDecoder : IImageDecoder
{
    /// <summary>共享实例。</summary>
    public static readonly TiffDecoder Instance = new();

    private static readonly ImageFormatInfo TiffFormat = new("TIFF", "image/tiff", ".tiff");

    private TiffDecoder()
    {
    }

    /// <inheritdoc />
    public ImageFormatInfo Format => TiffFormat;

    /// <inheritdoc />
    public bool IsMatch(ReadOnlySpan<byte> header) => TiffHeader.IsMatch(header);

    /// <inheritdoc />
    public ImageInfo Identify(ReadOnlySpan<byte> data, ImageDecodeOptions options)
    {
        Check.NotNull(options);

        var layout = TiffImageLayout.Read(data);
        var swap = options.AutoOrient && OrientationTransform.SwapsDimensions(layout.Orientation);
        return swap
            ? new ImageInfo(TiffFormat, layout.Height, layout.Width)
            : new ImageInfo(TiffFormat, layout.Width, layout.Height);
    }

    /// <inheritdoc />
    public RasterImage Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options, CancellationToken cancellationToken)
    {
        Check.NotNull(options);

        var layout = TiffImageLayout.Read(data);
        options.EnsureWithinLimit(layout.Width, layout.Height);

        var image = TiffRasterReader.Read(data, layout, cancellationToken);
        return options.AutoOrient ? OrientationTransform.Apply(image, layout.Orientation, cancellationToken) : image;
    }
}
