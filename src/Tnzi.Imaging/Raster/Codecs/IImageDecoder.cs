namespace Tnzi.Imaging.Raster.Codecs;

/// <summary>
/// 一种图片格式的解码器。
/// </summary>
/// <remarks>
/// <para>
/// 输入一律是<b>整份文件的字节</b>，不是流：解码器不必处理流的位置与部分读取，
/// 每一次越界都是对一个已知长度的 span 的越界，必然被运行时拦下而不是读到别处。
/// 调用方（<see cref="ImageCodec"/>）负责把流读进内存，那部分字节本来就受上传大小限制。
/// </para>
/// <para>
/// 实现的硬性约束：
/// </para>
/// <list type="bullet">
/// <item>只能以 <see cref="ImageFormatException"/> 的子类或像素上限异常失败；
/// 任何其它异常（越界、溢出、空引用）都是解码器缺陷。</item>
/// <item>读完文件头、分配像素缓冲区<b>之前</b>调用 <see cref="ImageDecodeOptions.EnsureWithinLimit"/>；
/// 中间缓冲区（扫描行、条带、调色板）的大小只能由已经通过检查的尺寸推出，不能直接取文件里声明的长度。</item>
/// <item>每一个循环都要有由输入长度或已校验尺寸给出的上界，不能出现「读不到就不前进」的循环。</item>
/// <item>无状态、线程安全：同一个实例会被并发调用。</item>
/// </list>
/// </remarks>
internal interface IImageDecoder
{
    /// <summary>格式信息。</summary>
    ImageFormatInfo Format { get; }

    /// <summary>
    /// 文件开头的字节是不是这种格式（只看签名，不校验内容）。
    /// </summary>
    /// <param name="header">文件开头，最多 <see cref="ImageCodecRegistry.HeaderLength"/> 个字节，可能更短。</param>
    bool IsMatch(ReadOnlySpan<byte> header);

    /// <summary>
    /// 只读文件头，得到尺寸（方向校正之后的）。代价与图片大小无关。
    /// </summary>
    /// <param name="data">整份文件。</param>
    /// <param name="options">解码选项（方向校正会影响宽高）。</param>
    ImageInfo Identify(ReadOnlySpan<byte> data, ImageDecodeOptions options);

    /// <summary>
    /// 解码第一帧（页）。
    /// </summary>
    /// <param name="data">整份文件。</param>
    /// <param name="options">解码选项。</param>
    /// <param name="cancellationToken">取消令牌；大图解码按行检查。</param>
    RasterImage Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options, CancellationToken cancellationToken);
}
