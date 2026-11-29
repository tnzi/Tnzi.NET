namespace Tnzi.Imaging.Extensions;

/// <summary>
/// 位图的常用操作：加载、缩放、裁剪、编码、水印、缩略图、格式识别与感知哈希。
/// </summary>
/// <remarks>
/// 全部基于本包自己的引擎（<see cref="RasterImage"/>、<see cref="ImageCodec"/>、<see cref="RasterProcessing"/>、
/// <see cref="RasterCanvas"/>）。处理类方法一律返回新图，不修改入参。
/// </remarks>
public static class BitmapExtensions
{
    /// <summary>水印到图片边缘的距离（像素）。</summary>
    private const int WatermarkMargin = 10;

    /// <summary>
    /// 文字水印的字体偏好（Windows 与常见 Linux 发行版各有一部分）；都没装时回退到任意可用字体。
    /// </summary>
    private static readonly string[] WatermarkFonts = ["Arial", "Liberation Sans", "DejaVu Sans", "Noto Sans", "Verdana"];

    #region Load - 图片加载

    /// <summary>
    /// 从字节数组加载图片（第一帧）。
    /// </summary>
    /// <param name="bytes">图片字节数组</param>
    /// <returns>图片对象</returns>
    /// <remarks>
    /// 经 <see cref="ImageDecodeGuard"/> 解码：读完文件头就按像素上限判定，超过直接拒绝。
    /// 压缩字节数与解码后的内存没有关系：一个 200KB 的 PNG 可以声明 50000×50000。
    /// </remarks>
    public static RasterImage LoadFromBytes(byte[] bytes)
    {
        Check.NotNullOrEmpty(bytes);
        return ImageDecodeGuard.Load(bytes);
    }

    /// <summary>
    /// 从流加载图片（第一帧）。
    /// </summary>
    /// <param name="stream">图片流</param>
    /// <returns>图片对象</returns>
    /// <inheritdoc cref="LoadFromBytes"/>
    public static RasterImage LoadFromStream(Stream stream)
    {
        Check.NotNull(stream);
        return ImageDecodeGuard.Load(stream);
    }

    /// <summary>
    /// 从字节数组异步加载图片（第一帧）。
    /// </summary>
    /// <param name="bytes">图片字节数组</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>图片对象</returns>
    public static Task<RasterImage> LoadFromBytesAsync(byte[] bytes, CancellationToken cancellationToken = default)
    {
        Check.NotNullOrEmpty(bytes);
        return ImageDecodeGuard.LoadAsync(bytes, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// 从流异步加载图片（第一帧）。
    /// </summary>
    /// <param name="stream">图片流</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>图片对象</returns>
    public static Task<RasterImage> LoadFromStreamAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        Check.NotNull(stream);
        return ImageDecodeGuard.LoadAsync(stream, cancellationToken: cancellationToken);
    }

    #endregion

    #region Resize - 图片缩放

    /// <summary>
    /// 按指定尺寸缩放图片（双三次插值）。
    /// </summary>
    /// <param name="image">图片</param>
    /// <param name="width">目标宽度</param>
    /// <param name="height">目标高度</param>
    /// <param name="mode">缩放模式；默认保持宽高比放进目标框</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>缩放后的图片</returns>
    /// <exception cref="ImageDecodeLimitExceededException">目标像素数超过 <see cref="ImageDecodeGuard.MaxDecodePixels"/>。</exception>
    public static RasterImage Resize(this RasterImage image, int width, int height, ResizeMode mode = ResizeMode.Max, CancellationToken cancellationToken = default)
    {
        Check.NotNull(image);
        Check.GreaterThan(width, 0);
        Check.GreaterThan(height, 0);

        var (targetWidth, targetHeight) = mode == ResizeMode.Stretch
            ? (width, height)
            : FitWithin(image.Width, image.Height, width, height);

        // 放大会造出一张比任何解码结果都大的图：目标尺寸受同一个像素上限约束（缩小不会触发它）。
        ImageDecodeGuard.CreateOptions().EnsureWithinLimit(targetWidth, targetHeight);

        return RasterProcessing.Resize(image, targetWidth, targetHeight, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// 按比例缩放图片
    /// </summary>
    /// <param name="image">图片</param>
    /// <param name="scale">缩放比例（0-1之间）</param>
    /// <returns>缩放后的图片</returns>
    public static RasterImage Resize(this RasterImage image, float scale)
    {
        Check.NotNull(image);
        if (!(scale > 0) || scale > 1)
            throw new ArgumentException("Scale must be between 0 and 1.", nameof(scale));

        var newWidth = Math.Max(1, (int)(image.Width * scale));
        var newHeight = Math.Max(1, (int)(image.Height * scale));
        return Resize(image, newWidth, newHeight);
    }

    /// <summary>
    /// 按最大尺寸缩放（保持宽高比，只缩小不放大）
    /// </summary>
    /// <param name="image">图片</param>
    /// <param name="maxWidth">最大宽度</param>
    /// <param name="maxHeight">最大高度</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>缩放后的图片；本来就放得下时返回一份副本</returns>
    public static RasterImage ResizeToFit(this RasterImage image, int maxWidth, int maxHeight, CancellationToken cancellationToken = default)
    {
        Check.NotNull(image);
        Check.GreaterThan(maxWidth, 0);
        Check.GreaterThan(maxHeight, 0);

        var ratio = Math.Min((double)maxWidth / image.Width, (double)maxHeight / image.Height);
        if (ratio >= 1.0)
            return image.Clone();

        // 两边按同一个比例取整后直接缩到这个尺寸。不能再交给 ResizeMode.Max 拟合一遍：
        // 取整后的那一边会被当成新的约束，较短的一边截断 1 像素就能把另一边拉低一截（12000×3 缩到 11000 宽会变成 8000）。
        var newWidth = Math.Clamp((int)Math.Round(image.Width * ratio), 1, maxWidth);
        var newHeight = Math.Clamp((int)Math.Round(image.Height * ratio), 1, maxHeight);
        return Resize(image, newWidth, newHeight, ResizeMode.Stretch, cancellationToken);
    }

    /// <summary>
    /// 保持宽高比放进目标框：较紧的那一边等于目标，另一边按比例取整。
    /// </summary>
    private static (int Width, int Height) FitWithin(int sourceWidth, int sourceHeight, int width, int height)
    {
        var widthRatio = (double)width / sourceWidth;
        var heightRatio = (double)height / sourceHeight;

        return heightRatio < widthRatio
            ? (Math.Max(1, (int)Math.Round(sourceWidth * heightRatio)), height)
            : (width, Math.Max(1, (int)Math.Round(sourceHeight * widthRatio)));
    }

    #endregion

    #region Crop - 图片裁剪

    /// <summary>
    /// 裁剪图片
    /// </summary>
    /// <param name="image">图片</param>
    /// <param name="x">起始X坐标</param>
    /// <param name="y">起始Y坐标</param>
    /// <param name="width">裁剪宽度</param>
    /// <param name="height">裁剪高度</param>
    /// <returns>裁剪后的图片</returns>
    public static RasterImage Crop(this RasterImage image, int x, int y, int width, int height)
    {
        Check.NotNull(image);
        if (x < 0 || y < 0 || width <= 0 || height <= 0 || (long)x + width > image.Width || (long)y + height > image.Height)
            throw new ArgumentException("Crop parameters are out of image bounds.");

        return RasterProcessing.Crop(image, new Rectangle(x, y, width, height));
    }

    /// <summary>
    /// 从中心裁剪图片
    /// </summary>
    /// <param name="image">图片</param>
    /// <param name="width">裁剪宽度</param>
    /// <param name="height">裁剪高度</param>
    /// <returns>裁剪后的图片</returns>
    public static RasterImage CropFromCenter(this RasterImage image, int width, int height)
    {
        Check.NotNull(image);

        var x = (image.Width - width) / 2;
        var y = (image.Height - height) / 2;
        return Crop(image, x, y, width, height);
    }

    #endregion

    #region Compress - 图片压缩

    /// <summary>
    /// 压缩图片（JPEG格式）
    /// </summary>
    /// <param name="image">图片</param>
    /// <param name="quality">压缩质量（1-100）</param>
    /// <returns>压缩后的图片字节数组</returns>
    /// <remarks>JPEG 没有透明通道：半透明像素先叠在白底上再编码。</remarks>
    public static byte[] CompressAsJpeg(this RasterImage image, int quality = 85)
    {
        Check.NotNull(image);
        Check.InRange(quality, 1, 100);

        return ImageCodec.EncodeJpeg(image, quality);
    }

    /// <summary>
    /// 压缩图片（PNG格式）
    /// </summary>
    /// <param name="image">图片</param>
    /// <param name="compressionLevel">压缩级别（0-9）</param>
    /// <returns>压缩后的图片字节数组</returns>
    public static byte[] CompressAsPng(this RasterImage image, int compressionLevel = 6)
    {
        Check.NotNull(image);
        Check.InRange(compressionLevel, 0, 9);

        return ImageCodec.EncodePng(image, compressionLevel);
    }

    #endregion

    #region Watermark - 水印

    /// <summary>
    /// 添加文字水印（粗体）
    /// </summary>
    /// <param name="image">图片</param>
    /// <param name="text">水印文字</param>
    /// <param name="fontSize">字体大小（像素）</param>
    /// <param name="color">文字颜色；默认白色</param>
    /// <param name="position">水印位置</param>
    /// <param name="opacity">透明度（0-1）</param>
    /// <returns>添加水印后的图片</returns>
    public static RasterImage AddTextWatermark(
        this RasterImage image,
        string text,
        int fontSize = 20,
        Rgba32 color = default,
        WatermarkPosition position = WatermarkPosition.BottomRight,
        float opacity = 0.5f)
    {
        Check.NotNull(image);
        Check.NotNullOrEmpty(text);
        Check.GreaterThan(fontSize, 0);
        Check.InRange(opacity, 0f, 1f);

        if (color == default)
            color = Rgba32.White;

        var font = FontResolver.Resolve(WatermarkFonts, text).CreateFont(fontSize, FontStyle.Bold);
        var textSize = font.MeasureText(text);
        var origin = GetWatermarkPosition(
            image.Width, image.Height, position,
            (int)Math.Ceiling(textSize.Width), (int)Math.Ceiling(textSize.Height));

        var clone = image.Clone();
        new RasterCanvas(clone).FillPath(
            color.WithAlpha(opacity),
            font.CreateTextPath(text, origin, HorizontalAlignment.Left, VerticalAlignment.Top));

        return clone;
    }

    /// <summary>
    /// 添加图片水印
    /// </summary>
    /// <param name="image">图片</param>
    /// <param name="watermarkImage">水印图片</param>
    /// <param name="position">水印位置</param>
    /// <param name="opacity">透明度（0-1）</param>
    /// <returns>添加水印后的图片</returns>
    public static RasterImage AddImageWatermark(
        this RasterImage image,
        RasterImage watermarkImage,
        WatermarkPosition position = WatermarkPosition.BottomRight,
        float opacity = 0.5f)
    {
        Check.NotNull(image);
        Check.NotNull(watermarkImage);
        Check.InRange(opacity, 0f, 1f);

        var origin = GetWatermarkPosition(image.Width, image.Height, position, watermarkImage.Width, watermarkImage.Height);

        var clone = image.Clone();
        new RasterCanvas(clone).DrawImage(watermarkImage, new Point((int)origin.X, (int)origin.Y), opacity);
        return clone;
    }

    private static PointF GetWatermarkPosition(int imageWidth, int imageHeight, WatermarkPosition position, int watermarkWidth, int watermarkHeight)
    {
        return position switch
        {
            WatermarkPosition.TopLeft => new PointF(WatermarkMargin, WatermarkMargin),
            WatermarkPosition.TopRight => new PointF(imageWidth - watermarkWidth - WatermarkMargin, WatermarkMargin),
            WatermarkPosition.BottomLeft => new PointF(WatermarkMargin, imageHeight - watermarkHeight - WatermarkMargin),
            WatermarkPosition.Center => new PointF((imageWidth - watermarkWidth) / 2f, (imageHeight - watermarkHeight) / 2f),
            _ => new PointF(imageWidth - watermarkWidth - WatermarkMargin, imageHeight - watermarkHeight - WatermarkMargin)
        };
    }

    #endregion

    #region Thumbnail - 缩略图

    /// <summary>
    /// 生成缩略图（保持宽高比，只缩小不放大）
    /// </summary>
    /// <param name="image">图片</param>
    /// <param name="width">缩略图宽度</param>
    /// <param name="height">缩略图高度</param>
    /// <returns>缩略图</returns>
    public static RasterImage GenerateThumbnail(this RasterImage image, int width, int height)
    {
        Check.NotNull(image);

        return ResizeToFit(image, width, height);
    }

    /// <summary>
    /// 生成正方形缩略图（从中心裁剪）
    /// </summary>
    /// <param name="image">图片</param>
    /// <param name="size">缩略图尺寸</param>
    /// <returns>缩略图</returns>
    public static RasterImage GenerateSquareThumbnail(this RasterImage image, int size)
    {
        Check.NotNull(image);

        var minSize = Math.Min(image.Width, image.Height);
        var cropped = CropFromCenter(image, minSize, minSize);
        return Resize(cropped, size, size);
    }

    #endregion

    #region Format Detection - 格式检测

    /// <summary>
    /// Detect image format from raw bytes by inspecting magic bytes (file signature).
    /// Returns null if the format is not recognized.
    /// </summary>
    /// <param name="bytes">Image file bytes (at least first 12 bytes needed)</param>
    /// <returns>Detected image format info, or null if not recognized</returns>
    /// <remarks>
    /// 比 <see cref="ImageCodec.DetectFormat"/> 认得的多一种：ICO 能识别但不能解码。
    /// </remarks>
    public static ImageFormatInfo? DetectFormat(byte[] bytes)
    {
        Check.NotNullOrEmpty(bytes);

        if (bytes.Length < 4)
            return null;

        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            return new ImageFormatInfo("PNG", "image/png", ".png");

        // JPEG: FF D8 FF
        if (bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return new ImageFormatInfo("JPEG", "image/jpeg", ".jpg");

        // GIF: 47 49 46 38
        if (bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x38)
            return new ImageFormatInfo("GIF", "image/gif", ".gif");

        // BMP: 42 4D
        if (bytes[0] == 0x42 && bytes[1] == 0x4D)
            return new ImageFormatInfo("BMP", "image/bmp", ".bmp");

        // WebP: RIFF....WEBP
        if (bytes.Length >= 12 && bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46
            && bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50)
            return new ImageFormatInfo("WebP", "image/webp", ".webp");

        // TIFF: 49 49 2A 00 (little-endian) or 4D 4D 00 2A (big-endian)
        if ((bytes[0] == 0x49 && bytes[1] == 0x49 && bytes[2] == 0x2A && bytes[3] == 0x00)
            || (bytes[0] == 0x4D && bytes[1] == 0x4D && bytes[2] == 0x00 && bytes[3] == 0x2A))
            return new ImageFormatInfo("TIFF", "image/tiff", ".tiff");

        // ICO: 00 00 01 00
        if (bytes[0] == 0x00 && bytes[1] == 0x00 && bytes[2] == 0x01 && bytes[3] == 0x00)
            return new ImageFormatInfo("ICO", "image/x-icon", ".ico");

        return null;
    }

    /// <summary>
    /// Detect image format from a stream by reading the first bytes.
    /// Stream position is restored after detection.
    /// </summary>
    /// <param name="stream">Image stream (must be seekable)</param>
    /// <returns>Detected image format info, or null if not recognized</returns>
    public static ImageFormatInfo? DetectFormat(Stream stream)
    {
        Check.NotNull(stream);

        if (!stream.CanSeek)
            throw new ArgumentException("Stream must be seekable for format detection.", nameof(stream));

        var originalPosition = stream.Position;
        var header = new byte[12];
        var bytesRead = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
        stream.Position = originalPosition;

        if (bytesRead < 4)
            return null;

        return DetectFormat(header.AsSpan(0, bytesRead).ToArray());
    }

    #endregion

    #region Image Hash - 图片指纹

    /// <summary>
    /// Compute a perceptual hash (pHash) of an image for deduplication and similarity detection.
    /// <para>
    /// Algorithm: resize to 8x8 grayscale, compute mean, generate 64-bit hash based on pixel > mean.
    /// Two images are considered similar if their hash Hamming distance is below a threshold (e.g., 5).
    /// </para>
    /// </summary>
    /// <param name="image">Source image</param>
    /// <returns>64-bit perceptual hash as hex string (16 characters)</returns>
    /// <remarks>
    /// 哈希值取决于缩放算法：换过缩放实现之后，同一张图算出的值可能与旧值差几个比特。
    /// 拿新旧哈希做比较时把阈值放宽一点，或者重新计算存量。
    /// </remarks>
    public static string ComputePerceptualHash(this RasterImage image)
    {
        Check.NotNull(image);

        // 1. Resize to 8x8
        var small = RasterProcessing.Resize(image, 8, 8);

        // 2. Convert to grayscale values
        var pixels = new double[64];
        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                var pixel = small[x, y];
                // ITU-R BT.709 luminance formula
                pixels[y * 8 + x] = 0.2126 * pixel.R + 0.7152 * pixel.G + 0.0722 * pixel.B;
            }
        }

        // 3. Compute mean
        var mean = pixels.Average();

        // 4. Generate hash: each bit = pixel > mean
        ulong hash = 0;
        for (var i = 0; i < 64; i++)
        {
            if (pixels[i] > mean)
                hash |= 1UL << i;
        }

        return hash.ToString("x16");
    }

    /// <summary>
    /// Compute the Hamming distance between two perceptual hashes.
    /// Lower values indicate more similar images.
    /// </summary>
    /// <param name="hash1">First hash (16-char hex string)</param>
    /// <param name="hash2">Second hash (16-char hex string)</param>
    /// <returns>Hamming distance (0 = identical, 64 = completely different)</returns>
    public static int HammingDistance(string hash1, string hash2)
    {
        Check.NotNullOrWhiteSpace(hash1);
        Check.NotNullOrWhiteSpace(hash2);

        if (hash1.Length != 16 || hash2.Length != 16)
            throw new ArgumentException("Hashes must be 16-character hex strings.");

        var val1 = Convert.ToUInt64(hash1, 16);
        var val2 = Convert.ToUInt64(hash2, 16);

        return BitOperations.PopCount(val1 ^ val2);
    }

    #endregion

    #region Format Conversion - 格式转换

    /// <summary>
    /// 转换为JPEG格式
    /// </summary>
    /// <param name="image">图片</param>
    /// <param name="quality">质量（1-100）</param>
    /// <returns>JPEG格式的字节数组</returns>
    public static byte[] ToJpeg(this RasterImage image, int quality = 90)
    {
        Check.NotNull(image);
        Check.InRange(quality, 1, 100);

        return ImageCodec.EncodeJpeg(image, quality);
    }

    /// <summary>
    /// 转换为PNG格式（默认压缩级别）
    /// </summary>
    /// <param name="image">图片</param>
    /// <returns>PNG格式的字节数组</returns>
    public static byte[] ToPng(this RasterImage image)
    {
        Check.NotNull(image);

        return ImageCodec.EncodePng(image);
    }

    /// <summary>
    /// 转换为WebP格式（无损）
    /// </summary>
    /// <param name="image">图片</param>
    /// <returns>WebP格式的字节数组</returns>
    /// <remarks>
    /// 本包的 WebP 编码器只写无损格式（VP8L）：像素逐个保留，透明通道照常保留，
    /// 体积通常小于同一张图的 PNG。需要有损压缩的场景用 <see cref="ToJpeg"/>。
    /// </remarks>
    public static byte[] ToWebP(this RasterImage image)
    {
        Check.NotNull(image);

        return ImageCodec.EncodeWebPLossless(image);
    }

    #endregion
}
