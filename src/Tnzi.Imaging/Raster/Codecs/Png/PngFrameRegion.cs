namespace Tnzi.Imaging.Raster.Codecs.Png;

/// <summary>
/// 要解的那一帧在画布（IHDR 尺寸）上的位置与尺寸：普通 PNG 是整幅画布，APNG 的第一个动画帧由 fcTL 给出。
/// </summary>
/// <param name="X">左边距。</param>
/// <param name="Y">上边距。</param>
/// <param name="Width">帧宽，至少 1。</param>
/// <param name="Height">帧高，至少 1。</param>
internal readonly record struct PngFrameRegion(int X, int Y, int Width, int Height)
{
    /// <summary>fcTL 数据的固定长度（PNG 规范第三版第 11.3.6.3 节）。</summary>
    public const int FrameControlLength = 26;

    /// <summary>整幅画布。</summary>
    public static PngFrameRegion Whole(PngHeader header) => new(0, 0, header.Width, header.Height);

    /// <summary>
    /// 解析 fcTL：序号、宽、高、左边距、上边距（各 4 字节大端），其后的延时与处置方式不影响第一帧的像素。
    /// </summary>
    /// <remarks>
    /// 帧必须非空且完全落在 IHDR 的画布之内（规范要求，也是这里唯一允许的形状）：
    /// 越界的帧意味着按帧宽高推出的行长与画布对不上，拒绝它，而不是指望后面的写入去裁剪。
    /// 比较按 long 进行，偏移加宽度不会绕回。
    /// </remarks>
    /// <exception cref="InvalidImageContentException">长度不对、帧为空或越出画布。</exception>
    public static PngFrameRegion Parse(ReadOnlySpan<byte> data, PngHeader header)
    {
        if (data.Length != FrameControlLength)
        {
            throw new InvalidImageContentException($"The APNG fcTL chunk is {data.Length} bytes long instead of {FrameControlLength}.");
        }

        var width = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
        var height = BinaryPrimitives.ReadUInt32BigEndian(data[8..]);
        var x = BinaryPrimitives.ReadUInt32BigEndian(data[12..]);
        var y = BinaryPrimitives.ReadUInt32BigEndian(data[16..]);
        if (width == 0 || height == 0 || (long)x + width > header.Width || (long)y + height > header.Height)
        {
            throw new InvalidImageContentException($"The first APNG frame ({width}x{height} at {x},{y}) does not fit the {header.Width}x{header.Height} canvas.");
        }

        return new PngFrameRegion((int)x, (int)y, (int)width, (int)height);
    }
}
