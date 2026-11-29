using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Tnzi.Imaging.Raster.Codecs.Png;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 手工拼 PNG 文件：签名、任意顺序与内容的块、zlib 数据。用于构造规范不允许、编码器也不会写出的输入。
/// </summary>
internal static class PngTestFiles
{
    public static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>13 字节的 IHDR 数据。</summary>
    public static byte[] Header(uint width, uint height, byte bitDepth = 8, byte colorType = 2, byte interlace = 0, byte compression = 0, byte filter = 0)
    {
        var data = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(data, width);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(4), height);
        data[8] = bitDepth;
        data[9] = colorType;
        data[10] = compression;
        data[11] = filter;
        data[12] = interlace;
        return data;
    }

    /// <summary>一个完整的块（长度、类型、数据、正确的 CRC）。</summary>
    public static byte[] Chunk(string type, ReadOnlySpan<byte> data)
    {
        var typeBytes = Encoding.ASCII.GetBytes(type);
        var chunk = new byte[12 + data.Length];
        BinaryPrimitives.WriteUInt32BigEndian(chunk, (uint)data.Length);
        typeBytes.CopyTo(chunk, 4);
        data.CopyTo(chunk.AsSpan(8));
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + data.Length), Crc32.Compute(typeBytes, data));
        return chunk;
    }

    /// <summary>签名加上给定的块。</summary>
    public static byte[] File(params byte[][] chunks)
    {
        using var output = new MemoryStream();
        output.Write(Signature);
        foreach (var chunk in chunks)
        {
            output.Write(chunk);
        }

        return output.ToArray();
    }

    /// <summary>zlib 压缩。</summary>
    public static byte[] Zlib(ReadOnlySpan<byte> raw)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            zlib.Write(raw);
        }

        return output.ToArray();
    }

    /// <summary>
    /// 一张最小的合法 RGB 图：每行滤波类型 0，像素按 (x, y) 生成。
    /// </summary>
    public static byte[] Rgb(int width, int height, Func<int, int, (byte R, byte G, byte B)> color)
    {
        var raw = RgbScanlines(width, height, color);
        return File(Chunk("IHDR", Header((uint)width, (uint)height)), Chunk("IDAT", Zlib(raw)), Chunk("IEND", []));
    }

    /// <summary>不压缩的 RGB 扫描行（每行一个 0 号滤波字节）。</summary>
    public static byte[] RgbScanlines(int width, int height, Func<int, int, (byte R, byte G, byte B)> color)
    {
        var raw = new byte[height * (1 + (width * 3))];
        for (var y = 0; y < height; y++)
        {
            var row = y * (1 + (width * 3));
            for (var x = 0; x < width; x++)
            {
                var (r, g, b) = color(x, y);
                raw[row + 1 + (x * 3)] = r;
                raw[row + 2 + (x * 3)] = g;
                raw[row + 3 + (x * 3)] = b;
            }
        }

        return raw;
    }

    /// <summary>解码结果按 R、G、B、A 排成字节。</summary>
    public static byte[] ToRgba(RasterImage image)
    {
        var pixels = image.GetPixelSpan();
        var bytes = new byte[pixels.Length * 4];
        for (var i = 0; i < pixels.Length; i++)
        {
            bytes[i * 4] = pixels[i].R;
            bytes[(i * 4) + 1] = pixels[i].G;
            bytes[(i * 4) + 2] = pixels[i].B;
            bytes[(i * 4) + 3] = pixels[i].A;
        }

        return bytes;
    }

    /// <summary>解码结果的 RGBA 字节的 SHA-256（小写十六进制）。</summary>
    public static string Sha256(RasterImage image) => Convert.ToHexStringLower(SHA256.HashData(ToRgba(image)));
}
