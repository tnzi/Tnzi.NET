namespace Tnzi.Imaging.Services;

/// <inheritdoc cref="IImageEditor"/>
/// <remarks>
/// <para>
/// 基于本包自己的引擎。<b>全程在内存里做，不落任何临时文件</b>：
/// 这个接口存在的场景通常正是「原件不许离开受控环境」，往磁盘写一份中间产物
/// 会在那条纪律上开一个谁都不会记得关的口子。
/// </para>
/// <para>
/// 产物<b>不携带原图的任何元数据</b>（EXIF 里的拍摄地点、设备序列号、缩略图）：编码器只写像素。
/// 方向标记在解码时就已经落到像素上，所以用户在页面上看到并框选的方向，就是这里处理的方向。
/// </para>
/// <para>
/// ★ <b>请求本身也是不可信输入。</b>请求体只有几百字节，却决定了要做多少计算：
/// 区域个数与 sigma 不设上限时，一个请求就能占满一个核几分钟。所以区域个数有上限
/// （<see cref="MaxRedactions"/>、<see cref="MaxBlurRegions"/>），sigma 由引擎夹在 64 以内且代价与 sigma 无关，
/// 遮挡把全部矩形合并后每个像素只写一次，整个编辑过程随取消令牌中止。
/// 请求参数不合法时抛 <see cref="ValidationException"/>（400），与解码失败同一个口径。
/// </para>
/// </remarks>
public class ImageEditor : IImageEditor
{
    /// <summary>一次请求最多的遮挡块数。</summary>
    /// <remarks>界面上的人工框选不会接近这个数；更多的块几乎只可能来自脚本。</remarks>
    public const int MaxRedactions = 256;

    /// <summary>一次请求最多的模糊区域数。</summary>
    /// <remarks>每个区域都是一次与面积成正比的卷积，比遮挡贵得多，所以上限更紧。</remarks>
    public const int MaxBlurRegions = 16;

    /// <summary>归一化坐标换算成像素后、取整之前让出的容差（单位：像素）。</summary>
    /// <remarks>覆盖双精度乘法的舍入误差（约 1e-15 × 边长），又远小于任何可见的内容。</remarks>
    private const double EdgeTolerance = 1e-9;

    /// <summary>本实现认得的扩展名。</summary>
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif", ".tif", ".tiff"
    };

    /// <inheritdoc />
    public bool CanEdit(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        return SupportedExtensions.Contains(Path.GetExtension(fileName));
    }

    /// <inheritdoc />
    /// <exception cref="ValidationException">文件类型不支持，或请求参数不合法（越界坐标、区域过多、质量、颜色）。</exception>
    /// <exception cref="ImageFormatException">源图不是受支持的图片或已损坏。</exception>
    /// <exception cref="ImageDecodeLimitExceededException">源图超过解码像素上限。</exception>
    public async Task<EditedImage> EditAsync(
        byte[] source,
        string sourceFileName,
        ImageEditRequest request,
        CancellationToken cancellationToken = default)
    {
        Check.NotNull(source);
        Check.NotNullOrWhiteSpace(sourceFileName);
        Check.NotNull(request);

        if (source.Length == 0)
        {
            // 空文件是上传来的内容不对，与坐标越界同属请求错误（400），不是调用方的编程错误。
            throw Invalid(nameof(source), "The source image is empty.");
        }

        if (!CanEdit(sourceFileName))
        {
            throw Invalid(nameof(sourceFileName), $"Image editing is not supported for '{Path.GetExtension(sourceFileName)}'.");
        }

        var redactions = request.Redactions ?? [];
        var blurRegions = request.BlurRegions ?? [];
        Validate(request, redactions, blurRegions);
        var fill = ParseColor(request.RedactionColor);

        // 经解码闸门：像素上限在读文件头时就判掉，不给"一份上传放倒一个进程"留口子。
        // ★ 只有首帧：遮挡框是在一张静止画面上框的，动画后面各帧里同一块内容可能挪了位置，
        //   把同一个框套到每一帧上并不保证遮住了它；而保留其余帧原样输出，等于把被遮的内容
        //   在第二帧起重新播放出来。产物与调用方看到并框选的那一帧一致。
        var image = await ImageDecodeGuard.LoadAsync(source, cancellationToken: cancellationToken);

        // 顺序固定：遮挡 -> 模糊 -> 裁切 -> 缩放。全部坐标相对源图，因此换算一次即可，
        // 且缩放排在最后：先缩放再遮挡会让遮挡落在插值过的像素上，边缘可能残留原始信息。
        var width = image.Width;
        var height = image.Height;
        var current = image;

        if (redactions.Count > 0)
        {
            current = current.Redact(redactions.Select(r => CoveringPixels(r, width, height)), fill);
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (blurRegions.Count > 0)
        {
            var regions = blurRegions.Select(r => CoveringPixels(r, width, height)).ToArray();
            current = RasterProcessing.GaussianBlur(current, request.BlurSigma, regions, cancellationToken);
        }

        if (request.Crop is { } crop)
        {
            current = RasterProcessing.Crop(current, CoveringPixels(crop, width, height));
        }

        if (request.MaxWidth > 0 || request.MaxHeight > 0)
        {
            // 只给了一边时，另一边取「不限」：用当前尺寸即可，ResizeToFit 取两者中较小的比例（只缩小不放大）。
            var maxWidth = request.MaxWidth > 0 ? request.MaxWidth : current.Width;
            var maxHeight = request.MaxHeight > 0 ? request.MaxHeight : current.Height;

            current = current.ResizeToFit(maxWidth, maxHeight, cancellationToken);
        }

        var format = request.OutputFormat ?? FormatOf(sourceFileName);
        cancellationToken.ThrowIfCancellationRequested();
        var content = Encode(current, format, request.Quality);

        return new EditedImage(content, format, current.Width, current.Height);
    }

    /// <summary>
    /// 归一化矩形 → 覆盖它的最小像素矩形：左上取下整、右下取上整。
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ 宁大勿小。遮挡框各边分别四舍五入的话，右下边缘可能向内缩一列或一行，
    /// 而那一列里有用户框住的内容；对遮挡来说，多涂一像素是无害的，少涂一像素就是泄露。
    /// 模糊与裁切用同一个口径：调用方框住的每一个像素都在结果里。
    /// </para>
    /// <para>
    /// 输入已经校验在单位正方形内且宽高为正，所以结果至少 1×1、且落在图内（贴着右边缘的极窄框也得到最后一列，而不是宽度 0）。
    /// </para>
    /// <para>
    /// 取整前先让出 <see cref="EdgeTolerance"/>：<c>(0.1 + 0.2) × 10</c> 在双精度下是 <c>3.0000000000000004</c>，
    /// 直接取上整会把一个恰好落在像素边界上的框多扩一整列，裁切 20% 拿到 30%。
    /// 这个容差远小于一个像素，让出它不会让任何被框住的可见内容落到框外。
    /// </para>
    /// </remarks>
    internal static Rectangle CoveringPixels(NormalizedRect rect, int width, int height)
    {
        var left = Math.Clamp((int)Math.Floor((rect.X * width) + EdgeTolerance), 0, width - 1);
        var top = Math.Clamp((int)Math.Floor((rect.Y * height) + EdgeTolerance), 0, height - 1);
        var right = Math.Clamp((int)Math.Ceiling(((rect.X + rect.Width) * width) - EdgeTolerance), left + 1, width);
        var bottom = Math.Clamp((int)Math.Ceiling(((rect.Y + rect.Height) * height) - EdgeTolerance), top + 1, height);

        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    /// <summary>
    /// 请求参数校验：越界的坐标一律拒绝，不做「尽力而为」的裁剪。
    /// </summary>
    /// <remarks>
    /// 越界几乎总是坐标系搞错了（拿像素当归一化、或者 Y 轴没翻），
    /// 而它的表现是「遮挡画在了图外」这种安静的失效：一张没遮干净的图比一个异常危险得多。
    /// 区域个数在解码之前就判掉：超出上限的请求不该先付一次解码的代价。
    /// </remarks>
    private static void Validate(ImageEditRequest request, IReadOnlyList<NormalizedRect> redactions, IReadOnlyList<NormalizedRect> blurRegions)
    {
        if (redactions.Count > MaxRedactions)
        {
            throw Invalid(nameof(request.Redactions), $"At most {MaxRedactions} redaction regions are allowed; got {redactions.Count}.");
        }

        if (blurRegions.Count > MaxBlurRegions)
        {
            throw Invalid(nameof(request.BlurRegions), $"At most {MaxBlurRegions} blur regions are allowed; got {blurRegions.Count}.");
        }

        foreach (var rect in redactions)
        {
            EnsureWithinUnitSquare(rect, nameof(request.Redactions), "Redaction region");
        }

        foreach (var rect in blurRegions)
        {
            EnsureWithinUnitSquare(rect, nameof(request.BlurRegions), "Blur region");
        }

        if (blurRegions.Count > 0 && !(request.BlurSigma > 0 && float.IsFinite(request.BlurSigma)))
        {
            throw Invalid(nameof(request.BlurSigma), $"BlurSigma must be a positive number; got {request.BlurSigma}.");
        }

        if (request.Crop is { } crop)
        {
            EnsureWithinUnitSquare(crop, nameof(request.Crop), "Crop region");
        }

        if (request.MaxWidth < 0 || request.MaxHeight < 0)
        {
            throw Invalid(nameof(request.MaxWidth), "MaxWidth and MaxHeight must not be negative.");
        }

        if (request.Quality is < 1 or > 100)
        {
            throw Invalid(nameof(request.Quality), "Quality must be between 1 and 100.");
        }

        if (request.OutputFormat is { } format && !Enum.IsDefined(format))
        {
            // 否则会静默编码成 JPEG，而返回值里报的却是那个未定义的值。
            throw Invalid(nameof(request.OutputFormat), $"'{format}' is not a supported output format.");
        }
    }

    private static void EnsureWithinUnitSquare(NormalizedRect rect, string field, string what)
    {
        if (!rect.IsWithinUnitSquare())
        {
            throw Invalid(field, $"{what} must be normalized to 0-1 with a positive size; got {rect}.");
        }
    }

    private static Rgba32? ParseColor(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return null;
        }

        return Rgba32.TryParseHex(hex, out var color)
            ? color
            : throw Invalid(nameof(ImageEditRequest.RedactionColor), $"'{hex}' is not a valid hex color.");
    }

    private static ValidationException Invalid(string field, string message) =>
        new(message, new Dictionary<string, string[]> { [field] = [message] });

    private static ImageOutputFormat FormatOf(string fileName)
        => Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".png" => ImageOutputFormat.Png,
            ".webp" => ImageOutputFormat.WebP,
            // 其余（bmp/gif/tiff）没有对应的输出选项，统一转 JPEG：
            // 编辑产物是给人看的派生物，不是归档原件。
            _ => ImageOutputFormat.Jpeg
        };

    /// <summary>
    /// 按输出格式编码。
    /// </summary>
    /// <remarks>
    /// WebP 写无损格式（本包的 WebP 编码器只有无损一种），<paramref name="quality"/> 只作用于 JPEG。
    /// </remarks>
    private static byte[] Encode(RasterImage image, ImageOutputFormat format, int quality) => format switch
    {
        ImageOutputFormat.Png => ImageCodec.EncodePng(image),
        ImageOutputFormat.WebP => ImageCodec.EncodeWebPLossless(image),
        _ => ImageCodec.EncodeJpeg(image, quality)
    };
}
