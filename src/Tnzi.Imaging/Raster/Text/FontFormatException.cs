namespace Tnzi.Imaging.Raster;

/// <summary>
/// 字体文件不是本包能用的 TrueType 轮廓字体：格式认不出来、是不支持的变体（CFF 轮廓、没有 Unicode 字符映射），
/// 或者内容损坏。
/// </summary>
/// <remarks>
/// <para>
/// 刻意是普通异常而不是业务异常：字体来自服务器自己的字体目录或部署时带上的文件，不是请求方送来的，
/// 读不了是部署问题，不该变成一次「请求有误」的 400。
/// </para>
/// <para>
/// 字体解析器对任何损坏或恶意的字体文件只允许以这个类型失败：越界、溢出、死循环、
/// 按文件里声明的数量无上限地分配内存，都是解析器自身的缺陷。
/// </para>
/// </remarks>
public sealed class FontFormatException : Exception
{
    /// <summary>
    /// 初始化一个 <see cref="FontFormatException"/> 类型的新实例。
    /// </summary>
    /// <param name="message">说明哪里不对（英文）。</param>
    public FontFormatException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// 初始化一个 <see cref="FontFormatException"/> 类型的新实例。
    /// </summary>
    /// <param name="message">说明哪里不对（英文）。</param>
    /// <param name="innerException">底层异常（例如读文件时的 I/O 错误）。</param>
    public FontFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
