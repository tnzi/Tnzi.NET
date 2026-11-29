namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 一帧解出的 YUV 4:2:0 平面，按整宏块网格分配（宽高向上取整到 16 的倍数）。
/// </summary>
/// <remarks>
/// 帧尺寸不是 16 的倍数时，最右一列与最下一行宏块超出画面的部分照常解码、滤波（规范要求预测与滤波在整宏块上进行），
/// 输出时再裁掉。分配之前尺寸已经过 <see cref="ImageDecodeOptions.EnsureWithinLimit"/>，
/// 整网格比画面多出的部分不超过每边 15 个像素。
/// </remarks>
internal sealed class Vp8Planes
{
    /// <summary>14 位尺寸对应的最大宏块数：⌈16383 / 16⌉。</summary>
    public const int MaxMacroblocksPerSide = 1024;

    /// <summary>
    /// 按宏块网格分配三个平面。
    /// </summary>
    /// <param name="macroblockColumns">宏块列数，1-1024。</param>
    /// <param name="macroblockRows">宏块行数，1-1024。</param>
    public Vp8Planes(int macroblockColumns, int macroblockRows)
    {
        Check.InRange(macroblockColumns, 1, MaxMacroblocksPerSide);
        Check.InRange(macroblockRows, 1, MaxMacroblocksPerSide);

        LumaStride = macroblockColumns * 16;
        ChromaStride = macroblockColumns * 8;
        Y = new byte[LumaStride * macroblockRows * 16];
        U = new byte[ChromaStride * macroblockRows * 8];
        V = new byte[ChromaStride * macroblockRows * 8];
    }

    /// <summary>亮度平面。</summary>
    public byte[] Y { get; }

    /// <summary>蓝色差平面。</summary>
    public byte[] U { get; }

    /// <summary>红色差平面。</summary>
    public byte[] V { get; }

    /// <summary>亮度平面的行距（字节）。</summary>
    public int LumaStride { get; }

    /// <summary>色度平面的行距（字节）。</summary>
    public int ChromaStride { get; }
}
