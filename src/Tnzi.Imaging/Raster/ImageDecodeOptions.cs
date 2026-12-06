namespace Tnzi.Imaging.Raster;

/// <summary>
/// 解码选项：像素上限与方向校正。
/// </summary>
/// <remarks>
/// <para>
/// ★ <see cref="MaxPixels"/> 是<b>闸门不是调优项</b>。压缩格式的字节数与解码后的内存没有关系：
/// 一个几百字节的 PNG 可以在文件头里声明 50000×50000。每个解码器读完文件头、
/// 在分配任何与尺寸成正比的内存<b>之前</b>调用 <see cref="EnsureWithinLimit"/>。
/// </para>
/// </remarks>
[ExperimentalApi(Reason = "The in-house raster engine is new; its surface may still grow and change as formats and operations are added")]
public sealed record ImageDecodeOptions
{
    /// <summary>
    /// 默认像素上限：4000 万（约 8000×5000），覆盖常见相机与扫描件。
    /// </summary>
    public const long DefaultMaxPixels = 40_000_000L;

    /// <summary>默认选项。</summary>
    public static ImageDecodeOptions Default { get; } = new();

    /// <summary>
    /// 解码后允许的最大像素数（宽 × 高）；0 或负数表示只受单个数组容量的限制。
    /// </summary>
    public long MaxPixels { get; init; } = DefaultMaxPixels;

    /// <summary>
    /// 是否按图片自带的方向标记把像素转正。默认是。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 认的标记与浏览器（Chromium）一致：JPEG 的 EXIF Orientation、TIFF 的 Orientation 标签、PNG 的 eXIf 块。
    /// WebP 里的 EXIF 方向浏览器不看，这里也不看：转了反而与用户在页面上看到的画面不一致。
    /// </para>
    /// <para>
    /// 手机照片几乎都是「传感器方向的像素 + 一个方向标记」，浏览器按标记显示。
    /// 不转正的话，用户在页面上框选的坐标与服务端处理的像素不是同一个坐标系：
    /// 遮挡框会落在别处，缩略图是横着的。本包输出时从不携带元数据，所以方向必须在解码时就落到像素上。
    /// </para>
    /// <para>
    /// 内存：镜像与旋转 180°（方向 2-4）就地完成；旋转 90° 与转置（方向 5-8，手机竖拍的照片几乎都是这一类）
    /// 要再写一份输出，转正那一刻峰值约为像素缓冲区的两倍（每像素 2 × 4 字节）。按 <see cref="MaxPixels"/> 估内存时按这个峰值算。
    /// </para>
    /// </remarks>
    public bool AutoOrient { get; init; } = true;

    /// <summary>
    /// 文件头声明的尺寸是否可以解码；不行就抛异常。解码器在分配像素缓冲区之前调用。
    /// </summary>
    /// <param name="width">声明的宽度。</param>
    /// <param name="height">声明的高度。</param>
    /// <exception cref="InvalidImageContentException">宽或高不是正数。</exception>
    /// <exception cref="ImageDecodeLimitExceededException">像素数超过上限，或者放不进一个数组。</exception>
    public void EnsureWithinLimit(long width, long height)
    {
        if (width <= 0 || height <= 0)
        {
            throw new InvalidImageContentException($"The image declares a size of {width}x{height}.");
        }

        if (width > int.MaxValue || height > int.MaxValue)
        {
            throw new ImageDecodeLimitExceededException(ClampToInt(width), ClampToInt(height), long.MaxValue, EffectiveLimit);
        }

        var pixels = width * height;
        if (pixels > EffectiveLimit)
        {
            throw new ImageDecodeLimitExceededException((int)width, (int)height, pixels, EffectiveLimit);
        }
    }

    /// <summary>实际生效的上限：配置的上限与单个数组容量取小。</summary>
    private long EffectiveLimit => MaxPixels > 0 ? Math.Min(MaxPixels, Array.MaxLength) : Array.MaxLength;

    private static int ClampToInt(long value) => value > int.MaxValue ? int.MaxValue : (int)value;
}
