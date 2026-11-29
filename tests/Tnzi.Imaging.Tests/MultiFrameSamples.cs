namespace Tnzi.Imaging.Tests;

/// <summary>
/// 多帧样本：每帧颜色各不相同的动画与多页文件，以及逐字节拼出来的「大画布 + 极小帧」GIF。
/// </summary>
internal static class MultiFrameSamples
{
    /// <summary>
    /// 提交在 <c>Raster/MultiFrame/Assets/</c> 下的 4 帧样本（由同目录的 <c>generate.sh</c> 用 ImageMagick 生成）：
    /// 40×40，第 i 帧整幅填 <see cref="FrameColor"/>(i)。
    /// </summary>
    /// <param name="fileName"><c>anim4.gif</c>、<c>anim4.webp</c> 或 <c>pages4.tiff</c>。</param>
    public static byte[] FourFrames(string fileName) => RasterAssert.ReadAsset($"Raster/MultiFrame/Assets/{fileName}");

    /// <summary>
    /// 每帧一个颜色，且都不是黑色（遮挡的默认填充色），好断言「拿到的是哪一帧、被遮住了没有」。
    /// </summary>
    public static Rgba32 FrameColor(int index) => new((byte)(40 + index * 40 % 200), 200, (byte)(255 - index * 30 % 200));

    /// <summary>
    /// 攻击形态：画布声明 <paramref name="width"/>×<paramref name="height"/>，随后是 <paramref name="frames"/> 个
    /// 1×1 的子图。每帧只占十几个字节，而解码器给每一帧都分配一整张画布。
    /// </summary>
    /// <remarks>
    /// 逐字节拼而不用编码器：编码器会把每帧写成整幅画布的数据，样本就不再是「文件极小、声明极大」那个形状。
    /// </remarks>
    public static byte[] GifWithTinyFrames(int width, int height, int frames)
    {
        var gif = new List<byte>();
        gif.AddRange("GIF89a"u8.ToArray());

        // 逻辑屏幕描述符：宽、高（小端），带一张 2 色的全局色表
        gif.AddRange(LittleEndian16(width));
        gif.AddRange(LittleEndian16(height));
        gif.Add(0x80);  // 有全局色表，色表大小 2^(0+1) = 2
        gif.Add(0x00);  // 背景色索引
        gif.Add(0x00);  // 像素宽高比
        gif.AddRange([0x10, 0x20, 0x30, 0xF0, 0xE0, 0xD0]);

        for (var i = 0; i < frames; i++)
        {
            // 图像描述符：左上角 (0,0)，1×1，无局部色表
            gif.Add(0x2C);
            gif.AddRange(LittleEndian16(0));
            gif.AddRange(LittleEndian16(0));
            gif.AddRange(LittleEndian16(1));
            gif.AddRange(LittleEndian16(1));
            gif.Add(0x00);

            // LZW：最小码长 2；码流为 清除(4)、像素 0、结束(5)，每码 3 位、低位在前打包成 0x44 0x01
            gif.Add(0x02);
            gif.AddRange([0x02, 0x44, 0x01, 0x00]);
        }

        gif.Add(0x3B);
        return [.. gif];
    }

    private static byte[] LittleEndian16(int value) => [(byte)value, (byte)(value >> 8)];
}
