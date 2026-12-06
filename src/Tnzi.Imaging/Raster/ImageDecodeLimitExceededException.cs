namespace Tnzi.Imaging.Raster;

/// <summary>
/// 图片大到不能解码：像素数超过解码上限，或者超过某个格式、某个用途自己的尺寸上限（单行字节数、边长）。
/// </summary>
/// <remarks>
/// 刻意是<b>业务异常</b>而不是崩溃：这是一次可以被拒绝的请求，
/// 调用方应当把它变成 400 而不是 500。它在解码器读完文件头、分配像素之前抛出，
/// 所以被拒绝的图片不占用与其声明尺寸成正比的内存。
/// </remarks>
public class ImageDecodeLimitExceededException : BusinessException
{
    /// <summary>
    /// 像素数超过上限。
    /// </summary>
    /// <param name="width">声明的宽度。</param>
    /// <param name="height">声明的高度。</param>
    /// <param name="pixels">要解码的像素总数。</param>
    /// <param name="limit">当前像素上限。</param>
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

    /// <summary>
    /// 超过的不是像素上限，而是别的尺寸上限（例如一行的字节数、单边的像素数）。
    /// </summary>
    /// <param name="width">声明的宽度。</param>
    /// <param name="height">声明的高度。</param>
    /// <param name="message">说明超过了哪个上限（英文，会交给客户端）。</param>
    /// <remarks><see cref="Limit"/> 为 <c>null</c>：那个上限不是像素数，原因只在 <paramref name="message"/> 里。</remarks>
    public ImageDecodeLimitExceededException(int width, int height, string message)
        : base(message, ErrorCodes.VALIDATION_ERROR, 400)
    {
        Width = width;
        Height = height;
        Pixels = (long)width * height;
    }

    /// <summary>声明的宽度。</summary>
    public int Width { get; }

    /// <summary>声明的高度。</summary>
    public int Height { get; }

    /// <summary>要解码的像素总数（宽 × 高）。</summary>
    public long Pixels { get; }

    /// <summary>超过的像素上限；超过的是别的上限（单行字节数、边长）时为 <c>null</c>，原因见 <see cref="Exception.Message"/>。</summary>
    public long? Limit { get; }
}
