namespace Tnzi.Imaging.Raster;

/// <summary>
/// 输入的字节不是一张本包能解码的图片：格式认不出来，或者内容损坏。
/// </summary>
/// <remarks>
/// <para>
/// 刻意是<b>业务异常（400）</b>而不是崩溃：图片几乎总是外来的（上传、扫描回传），
/// 认不出或解不开是请求方的问题，调用方应当把它变成一次被拒绝的请求，而不是一条 500。
/// </para>
/// <para>
/// 解码器对任何恶意或损坏的输入只允许以这个类型（或 <see cref="ImageDecodeLimitExceededException"/>）失败：
/// 越界、溢出、死循环、按文件里声明的长度无上限地分配内存，都是解码器自身的缺陷。
/// </para>
/// </remarks>
public abstract class ImageFormatException : BusinessException
{
    /// <summary>
    /// 初始化一个 <see cref="ImageFormatException"/> 类型的新实例。
    /// </summary>
    /// <param name="message">说明哪里不对（英文，会交给客户端）。</param>
    protected ImageFormatException(string message)
        : base(message, ErrorCodes.VALIDATION_ERROR, 400)
    {
    }

    /// <summary>
    /// 初始化一个 <see cref="ImageFormatException"/> 类型的新实例。
    /// </summary>
    /// <param name="message">说明哪里不对（英文，会交给客户端）。</param>
    /// <param name="innerException">底层异常（例如解压流报出的数据错误）。</param>
    protected ImageFormatException(string message, Exception innerException)
        : base(message, innerException, ErrorCodes.VALIDATION_ERROR, 400)
    {
    }
}
