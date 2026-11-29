using System.Buffers.Binary;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 手工拼 BMP 文件：文件头、40 字节信息头（或 core 头）、调色板与像素数据，字段可以任意填。
/// </summary>
internal static class BmpTestFiles
{
    /// <summary>
    /// BITMAPINFOHEADER（或同样布局的 OS/2 2.x 头）的文件。
    /// </summary>
    /// <param name="width">biWidth。</param>
    /// <param name="height">biHeight（负数 = 自上而下）。</param>
    /// <param name="bitCount">biBitCount。</param>
    /// <param name="compression">biCompression。</param>
    /// <param name="palette">调色板字节（BGRA 四元组），紧跟信息头与 <paramref name="masks"/>。</param>
    /// <param name="pixels">像素数据。</param>
    /// <param name="masks">40 字节头之后的掩码字节（BI_BITFIELDS 时 12 个）。</param>
    /// <param name="colorsUsed">biClrUsed。</param>
    /// <param name="pixelOffset">bfOffBits；null 时指向调色板之后。</param>
    /// <param name="headerSize">信息头长度：40，或 64（OS/2 2.x，多出的 24 字节填 0）。</param>
    public static byte[] Info(int width, int height, ushort bitCount, uint compression, byte[] palette, byte[] pixels, byte[]? masks = null, uint colorsUsed = 0, uint? pixelOffset = null, int headerSize = 40)
    {
        masks ??= [];
        var header = new byte[headerSize];
        BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)headerSize);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), width);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(8), height);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(12), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(14), bitCount);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(16), compression);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(20), (uint)pixels.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(32), colorsUsed);
        return File([.. header, .. masks, .. palette], pixels, pixelOffset);
    }

    /// <summary>文件头 + 头部字节 + 像素数据。</summary>
    public static byte[] File(byte[] headers, byte[] pixels, uint? pixelOffset = null)
    {
        var file = new byte[14 + headers.Length + pixels.Length];
        file[0] = (byte)'B';
        file[1] = (byte)'M';
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(2), (uint)file.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(10), pixelOffset ?? (uint)(14 + headers.Length));
        headers.CopyTo(file, 14);
        pixels.CopyTo(file, 14 + headers.Length);
        return file;
    }

    /// <summary>调色板：给定的 RGB 颜色依次写成 BGRA 四元组。</summary>
    public static byte[] Palette(params (byte R, byte G, byte B)[] colors) => [.. colors.SelectMany(c => new byte[] { c.B, c.G, c.R, 0 })];
}
