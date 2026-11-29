namespace Tnzi.Imaging.Raster.Codecs.Png;

/// <summary>
/// 解码器认得的块类型（PNG 规范第 11 节），按大端读成一个 32 位整数比较。
/// </summary>
internal static class PngChunkType
{
    /// <summary>图像头（第 11.2.2 节），必须是第一个块且只出现一次。</summary>
    public const uint Header = 0x49484452u; // "IHDR"

    /// <summary>调色板（第 11.2.3 节）。</summary>
    public const uint Palette = 0x504C5445u; // "PLTE"

    /// <summary>图像数据（第 11.2.4 节），可以分成多个连续的块。</summary>
    public const uint Data = 0x49444154u; // "IDAT"

    /// <summary>图像结束（第 11.2.5 节）。</summary>
    public const uint End = 0x49454E44u; // "IEND"

    /// <summary>透明度（第 11.3.2.1 节）。</summary>
    public const uint Transparency = 0x74524E53u; // "tRNS"

    /// <summary>Exif 数据（PNG 规范第三版第 11.3.6.1 节），只认 IDAT 之前的那个。</summary>
    public const uint Exif = 0x65584966u; // "eXIf"

    /// <summary>APNG 动画控制（PNG 规范第三版第 11.3.6.2 节）：出现在 IDAT 之前即为动画 PNG。</summary>
    public const uint AnimationControl = 0x6163544Cu; // "acTL"

    /// <summary>APNG 帧控制：帧的尺寸与位置；出现在 IDAT 之前表示 IDAT 就是第一帧。</summary>
    public const uint FrameControl = 0x6663544Cu; // "fcTL"

    /// <summary>APNG 帧数据：4 字节序号后跟与 IDAT 同格式的 zlib 数据。</summary>
    public const uint FrameData = 0x66644154u; // "fdAT"

    /// <summary>
    /// 块类型第一个字节的第 5 位（大小写位）：0 = 关键块，1 = 辅助块（第 5.4 节）。
    /// </summary>
    private const uint AncillaryBit = 0x20000000u;

    /// <summary>是否关键块：不认得的关键块意味着解码器无法正确显示这张图（第 5.4 节）。</summary>
    public static bool IsCritical(uint type) => (type & AncillaryBit) == 0;

    /// <summary>块类型的四个字节（用于异常信息）。</summary>
    public static string ToText(uint type) => string.Create(4, type, static (chars, value) =>
    {
        for (var i = 0; i < 4; i++)
        {
            var b = (byte)(value >> (24 - (8 * i)));
            chars[i] = b is >= 0x20 and < 0x7F ? (char)b : '?';
        }
    });
}
