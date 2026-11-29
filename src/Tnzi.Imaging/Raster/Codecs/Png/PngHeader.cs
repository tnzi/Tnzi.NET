namespace Tnzi.Imaging.Raster.Codecs.Png;

/// <summary>
/// 校验过的 IHDR（PNG 规范第 11.2.2 节）。
/// </summary>
/// <param name="Width">宽度，1 到 2^31-1。</param>
/// <param name="Height">高度，1 到 2^31-1。</param>
/// <param name="BitDepth">每个样本的位数。</param>
/// <param name="ColorType">颜色类型。</param>
/// <param name="Interlaced">是否 Adam7 隔行。</param>
internal readonly record struct PngHeader(int Width, int Height, int BitDepth, PngColorType ColorType, bool Interlaced)
{
    /// <summary>IHDR 数据的固定长度（第 11.2.2 节）。</summary>
    public const int Length = 13;

    /// <summary>规范允许的最大宽高：2^31-1（第 11.2.2 节）。</summary>
    private const uint MaxDimension = int.MaxValue;

    /// <summary>唯一定义过的压缩方法：deflate（第 10 节）。</summary>
    private const byte DeflateCompression = 0;

    /// <summary>唯一定义过的滤波方法：自适应五种滤波（第 9 节）。</summary>
    private const byte AdaptiveFiltering = 0;

    /// <summary>不隔行。</summary>
    private const byte NoInterlace = 0;

    /// <summary>Adam7 隔行（第 8.2 节）。</summary>
    private const byte Adam7Interlace = 1;

    /// <summary>每个像素的样本数。</summary>
    public int Channels => ColorType switch
    {
        PngColorType.Truecolor => 3,
        PngColorType.GrayscaleAlpha => 2,
        PngColorType.TruecolorAlpha => 4,
        _ => 1
    };

    /// <summary>每个像素的位数。</summary>
    public int BitsPerPixel => Channels * BitDepth;

    /// <summary>
    /// 滤波时「左边相邻像素」的字节距离：一个完整像素的字节数，不足一个字节按 1（第 9.2 节）。
    /// </summary>
    public int FilterStride => Math.Max(1, BitsPerPixel / 8);

    /// <summary>
    /// 宽 <paramref name="width"/> 个像素的一行占多少字节（不含滤波类型字节）。
    /// </summary>
    /// <remarks>按 long 算：宽度可达 2^31-1、每像素 64 位，乘积放不进 int。</remarks>
    public long RowBytes(long width) => ((width * BitsPerPixel) + 7) / 8;

    /// <summary>
    /// 解析并校验 IHDR 的 13 个字节。
    /// </summary>
    /// <remarks>
    /// 每一个字段都按规范逐一校验，因为后面所有的缓冲区大小都由它们推出：
    /// 非法的类型与位深组合会让每像素位数与解码分支对不上，零或超过 2^31-1 的尺寸会让行长计算溢出。
    /// </remarks>
    /// <exception cref="InvalidImageContentException">任何字段不合法。</exception>
    public static PngHeader Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length != Length)
        {
            throw new InvalidImageContentException($"The PNG IHDR chunk is {data.Length} bytes long instead of {Length}.");
        }

        var width = BinaryPrimitives.ReadUInt32BigEndian(data);
        var height = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
        if (width == 0 || height == 0 || width > MaxDimension || height > MaxDimension)
        {
            throw new InvalidImageContentException($"The PNG image declares a size of {width}x{height}.");
        }

        var bitDepth = data[8];
        var colorType = data[9];
        if (!IsLegalCombination(colorType, bitDepth))
        {
            throw new InvalidImageContentException($"The PNG image declares color type {colorType} with bit depth {bitDepth}, which the specification does not allow.");
        }

        if (data[10] != DeflateCompression)
        {
            throw new InvalidImageContentException($"The PNG image declares compression method {data[10]}; only 0 (deflate) is defined.");
        }

        if (data[11] != AdaptiveFiltering)
        {
            throw new InvalidImageContentException($"The PNG image declares filter method {data[11]}; only 0 is defined.");
        }

        if (data[12] is not (NoInterlace or Adam7Interlace))
        {
            throw new InvalidImageContentException($"The PNG image declares interlace method {data[12]}; only 0 and 1 are defined.");
        }

        return new PngHeader((int)width, (int)height, bitDepth, (PngColorType)colorType, data[12] == Adam7Interlace);
    }

    /// <summary>规范表 11.1 允许的颜色类型与位深组合。</summary>
    private static bool IsLegalCombination(byte colorType, byte bitDepth) => (PngColorType)colorType switch
    {
        PngColorType.Grayscale => bitDepth is 1 or 2 or 4 or 8 or 16,
        PngColorType.Indexed => bitDepth is 1 or 2 or 4 or 8,
        PngColorType.Truecolor or PngColorType.GrayscaleAlpha or PngColorType.TruecolorAlpha => bitDepth is 8 or 16,
        _ => false
    };
}
