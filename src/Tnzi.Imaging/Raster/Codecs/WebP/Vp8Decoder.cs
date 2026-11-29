namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 有损 WebP 的图像数据：VP8 关键帧解码器（RFC 6386），输入是 WebP「VP8 」块的内容。
/// </summary>
/// <remarks>
/// <para>
/// 容器（RIFF、VP8X、ALPH、动画）由 WebP 解码器处理，它把「VP8 」块的内容交到这里，得到一张不透明的图，
/// 有 ALPH 块时再自己叠上 alpha。这里只认关键帧：WebP 里出现帧间帧只能是损坏的数据。
/// </para>
/// <para>
/// 输出与 libwebp 默认配置的解码结果逐位一致（fancy 上采样、libwebp 的定点 YUV 转 RGB、不加抖动），
/// 即浏览器、ImageMagick 与 Pillow 显示的像素。
/// </para>
/// <para>
/// 安全：先读并校验 10 字节的帧标记（关键帧、版本、第一分区大小不超出数据、起始码、非零尺寸），
/// 再用 <see cref="ImageDecodeOptions.EnsureWithinLimit"/> 判尺寸，之后才分配任何与尺寸成正比的内存。
/// 无状态、线程安全：每次调用的全部状态都在一个新建的 <see cref="Vp8FrameDecoder"/> 里。
/// 失败只会是 <see cref="InvalidImageContentException"/>、像素上限异常或 <see cref="OperationCanceledException"/>。
/// </para>
/// </remarks>
internal static class Vp8Decoder
{
    /// <summary>
    /// 从 VP8 关键帧的帧头读出画面尺寸（不解码）。
    /// </summary>
    /// <param name="vp8Payload">WebP「VP8 」块的内容，从帧标记开始。</param>
    /// <exception cref="InvalidImageContentException">帧头截断或不合法。</exception>
    public static (int Width, int Height) ReadSize(ReadOnlySpan<byte> vp8Payload)
    {
        var tag = Vp8FrameTag.Read(vp8Payload);
        return (tag.Width, tag.Height);
    }

    /// <summary>
    /// 解码一个 VP8 关键帧，得到画面尺寸的不透明图（alpha 全为 255）。
    /// </summary>
    /// <param name="vp8Payload">WebP「VP8 」块的内容，从帧标记开始。</param>
    /// <param name="options">解码选项（像素上限）。</param>
    /// <param name="cancellationToken">取消令牌，每行宏块与每 16 行输出检查一次。</param>
    /// <exception cref="InvalidImageContentException">数据损坏或截断。</exception>
    public static RasterImage Decode(ReadOnlySpan<byte> vp8Payload, ImageDecodeOptions options, CancellationToken cancellationToken)
    {
        Check.NotNull(options);

        var tag = Vp8FrameTag.Read(vp8Payload);
        options.EnsureWithinLimit(tag.Width, tag.Height);
        cancellationToken.ThrowIfCancellationRequested();

        // 布尔解码器要同时持有多个分区，拷一份进托管数组（大小就是输入本身，不受声明尺寸影响）
        var decoder = new Vp8FrameDecoder(vp8Payload.ToArray(), tag);
        return decoder.Decode(cancellationToken);
    }
}
