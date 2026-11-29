namespace Tnzi.Imaging.Services;

/// <summary>
/// 解码闸门：外来图片（上传、扫描回传、渲染产物）的统一解码入口，带着模块配置的像素上限。
/// </summary>
/// <remarks>
/// <para>
/// 压缩格式的字节数与解码后的内存<b>没有关系</b>：一个 200KB 的 PNG 可以声明 50000×50000，
/// 解码时要 10 TB，而请求本身看起来完全正常。<see cref="MaxDecodePixels"/> 是这道闸门的上限，
/// 由解码器在读完文件头、分配像素<b>之前</b>判定（见 <see cref="ImageDecodeOptions.EnsureWithinLimit"/>），
/// 超过时抛 <see cref="ImageDecodeLimitExceededException"/>（400）。
/// </para>
/// <para>
/// ★ 它是<b>闸门不是调优项</b>（与 <c>Tnzi.Documents</c> 的 <c>MaxPagePixels</c> 同一条纪律）：
/// 没有它，「图片处理」这个能力本身就是一个拒绝服务入口。
/// </para>
/// <para>
/// 只解第一帧（页）：动画 GIF / WebP 与多页 TIFF 的其余帧既不识别也不解码，
/// 所以帧数不会成为一个由上传者决定的内存乘数。
/// </para>
/// <para>
/// 做成静态是因为解码入口里有静态扩展方法（<c>BitmapExtensions.LoadFrom*</c>），
/// 而闸门必须覆盖<b>所有</b>入口：只保护拿得到 DI 的调用方，等于把最容易被忘记的那些入口留在外面。
/// </para>
/// <para>
/// 输入一律先完整读进内存再解码：解码器按已知长度的字节工作，不处理流的部分读取。
/// 缓冲的是<b>压缩后</b>的字节，那部分本来就受上传大小限制；真正会撑爆进程的是解码后的位图。
/// </para>
/// </remarks>
public static class ImageDecodeGuard
{
    /// <summary>
    /// 默认像素上限：4000 万（约 8000×5000）。
    /// </summary>
    /// <remarks>
    /// 与 <c>Tnzi.Documents</c> 的 <c>PdfRasterOptions.DefaultMaxPagePixels</c> 同量级。
    /// 覆盖常见相机与扫描件，挡住的是那些只可能来自攻击或误操作的尺寸。
    /// </remarks>
    public const long DefaultMaxDecodePixels = ImageDecodeOptions.DefaultMaxPixels;

    private static long _maxDecodePixels = DefaultMaxDecodePixels;

    /// <summary>
    /// 当前像素上限（0 或负数表示只受单个数组容量的限制）。
    /// </summary>
    /// <remarks>
    /// 由 <c>ImagingModule</c> 在启动时按 <c>Imaging:MaxDecodePixels</c> 设置一次。
    /// </remarks>
    public static long MaxDecodePixels
    {
        get => Interlocked.Read(ref _maxDecodePixels);
        set => Interlocked.Exchange(ref _maxDecodePixels, value);
    }

    /// <summary>
    /// 按上限解码字节数组（第一帧）。
    /// </summary>
    /// <param name="bytes">整份图片文件。</param>
    /// <param name="maxPixels">本次的像素上限；为 null 时用 <see cref="MaxDecodePixels"/>。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>解出的图。</returns>
    /// <exception cref="UnknownImageFormatException">不是受支持格式的图片。</exception>
    /// <exception cref="InvalidImageContentException">内容损坏。</exception>
    /// <exception cref="ImageDecodeLimitExceededException">像素数超过上限。</exception>
    /// <remarks>解码是纯计算，在调用线程上同步完成；参数错误同步抛出，解码失败经返回的任务交出。</remarks>
    public static Task<RasterImage> LoadAsync(byte[] bytes, long? maxPixels = null, CancellationToken cancellationToken = default)
    {
        Check.NotNullOrEmpty(bytes);

        try
        {
            return Task.FromResult(Decode(bytes, maxPixels, cancellationToken));
        }
        catch (Exception ex)
        {
            return Task.FromException<RasterImage>(ex);
        }
    }

    /// <summary>
    /// 按上限解码流（第一帧）。流从当前位置读到末尾。
    /// </summary>
    /// <inheritdoc cref="LoadAsync(byte[], long?, CancellationToken)"/>
    public static async Task<RasterImage> LoadAsync(Stream stream, long? maxPixels = null, CancellationToken cancellationToken = default)
    {
        Check.NotNull(stream);

        var bytes = await ReadAllAsync(stream, cancellationToken);
        return Decode(bytes, maxPixels, cancellationToken);
    }

    /// <summary>
    /// 同步版本（字节数组）。
    /// </summary>
    /// <inheritdoc cref="LoadAsync(byte[], long?, CancellationToken)"/>
    public static RasterImage Load(byte[] bytes, long? maxPixels = null)
    {
        Check.NotNullOrEmpty(bytes);
        return Decode(bytes, maxPixels, CancellationToken.None);
    }

    /// <summary>
    /// 同步版本（流）。流从当前位置读到末尾。
    /// </summary>
    /// <inheritdoc cref="LoadAsync(byte[], long?, CancellationToken)"/>
    public static RasterImage Load(Stream stream, long? maxPixels = null)
    {
        Check.NotNull(stream);

        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return Decode(buffer.ToArray(), maxPixels, CancellationToken.None);
    }

    /// <summary>
    /// 按当前上限得到的解码选项（给需要先 <see cref="ImageCodec.Identify"/> 再决定的调用方）。
    /// </summary>
    /// <param name="maxPixels">本次的像素上限；为 null 时用 <see cref="MaxDecodePixels"/>。</param>
    public static ImageDecodeOptions CreateOptions(long? maxPixels = null) => new() { MaxPixels = maxPixels ?? MaxDecodePixels };

    private static RasterImage Decode(byte[] bytes, long? maxPixels, CancellationToken cancellationToken)
        => ImageCodec.Decode(bytes, CreateOptions(maxPixels), cancellationToken);

    private static async Task<byte[]> ReadAllAsync(Stream stream, CancellationToken cancellationToken)
    {
        // 已经在内存里、从头读起的流直接取它的缓冲区，不再复制一份。
        if (stream is MemoryStream memory && memory.Position == 0 && memory.TryGetBuffer(out var segment)
            && segment.Offset == 0 && segment.Count == segment.Array!.Length)
        {
            return segment.Array;
        }

        using var buffer = stream.CanSeek && stream.Length - stream.Position is > 0 and <= int.MaxValue
            ? new MemoryStream((int)(stream.Length - stream.Position))
            : new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }
}
