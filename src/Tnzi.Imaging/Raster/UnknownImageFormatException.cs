namespace Tnzi.Imaging.Raster;

/// <summary>
/// 认不出这是哪种图片，或者认出来了但用的是本包不支持的变体（例如 BigTIFF、算术编码的 JPEG）。
/// </summary>
public sealed class UnknownImageFormatException : ImageFormatException
{
    /// <summary>
    /// 初始化一个 <see cref="UnknownImageFormatException"/> 类型的新实例。
    /// </summary>
    /// <param name="message">说明认不出或不支持什么（英文，会交给客户端）。</param>
    public UnknownImageFormatException(string message)
        : base(message)
    {
    }
}
