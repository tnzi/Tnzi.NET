namespace Tnzi.Imaging.Raster;

/// <summary>
/// 格式认出来了，但内容损坏或自相矛盾（截断、长度越界、校验和不符、压缩数据解不开）。
/// </summary>
public sealed class InvalidImageContentException : ImageFormatException
{
    /// <summary>
    /// 初始化一个 <see cref="InvalidImageContentException"/> 类型的新实例。
    /// </summary>
    /// <param name="message">说明哪里损坏（英文，会交给客户端）。</param>
    public InvalidImageContentException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// 初始化一个 <see cref="InvalidImageContentException"/> 类型的新实例。
    /// </summary>
    /// <param name="message">说明哪里损坏（英文，会交给客户端）。</param>
    /// <param name="innerException">底层异常（例如解压流报出的数据错误）。</param>
    public InvalidImageContentException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
