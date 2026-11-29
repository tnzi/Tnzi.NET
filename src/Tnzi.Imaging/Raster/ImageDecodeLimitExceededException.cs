namespace Tnzi.Imaging.Raster;

/// <summary>
/// 图片超过解码像素上限。
/// </summary>
/// <remarks>
/// 刻意是<b>业务异常</b>而不是崩溃：这是一次可以被拒绝的请求，
/// 调用方应当把它变成 400 而不是 500。它在解码器读完文件头、分配像素之前抛出，
/// 所以被拒绝的图片不占用与其声明尺寸成正比的内存。
/// </remarks>
public class ImageDecodeLimitExceededException : BusinessException
{
    /// <summary>
    /// 初始化一个 <see cref="ImageDecodeLimitExceededException"/> 类型的新实例。
    /// </summary>
    /// <param name="width">声明的宽度。</param>
    /// <param name="height">声明的高度。</param>
    /// <param name="pixels">要解码的像素总数。</param>
    /// <param name="limit">当前上限。</param>
    public ImageDecodeLimitExceededException(int width, int height, long pixels, long limit)
        : base(
            $"The image is {width}x{height} ({pixels} pixels), above the {limit} pixel decode limit.",
            ErrorCodes.VALIDATION_ERROR,
            400)
    {
        Width = width;
        Height = height;
        Pixels = pixels;
        Limit = limit;
    }

    /// <summary>声明的宽度。</summary>
    public int Width { get; }

    /// <summary>声明的高度。</summary>
    public int Height { get; }

    /// <summary>要解码的像素总数（宽 × 高）。</summary>
    public long Pixels { get; }

    /// <summary>当前上限。</summary>
    public long Limit { get; }
}
