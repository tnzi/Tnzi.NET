using System.Buffers.Binary;
using System.Text;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 手工拼 GIF 文件：头、逻辑屏幕、颜色表、任意块，以及一个只发字面码的最简 LZW 编码器。
/// </summary>
internal static class GifTestFiles
{
    /// <summary>"GIF89a" + 逻辑屏幕描述符（+ 全局颜色表）。</summary>
    public static byte[] Header(int width, int height, byte[]? globalTable = null, string version = "GIF89a")
    {
        var header = new byte[13];
        Encoding.ASCII.GetBytes(version).CopyTo(header, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(6), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(8), (ushort)height);
        if (globalTable is not null)
        {
            header[10] = (byte)(0x80 | TableSizeBits(globalTable.Length / 3));
        }

        return [.. header, .. globalTable ?? []];
    }

    /// <summary>图像描述符（+ 局部颜色表）+ 最小码长 + 数据子块链。</summary>
    public static byte[] Image(int left, int top, int width, int height, int minCodeSize, byte[] lzw, byte[]? localTable = null, bool interlaced = false)
    {
        var descriptor = new byte[10];
        descriptor[0] = 0x2C;
        BinaryPrimitives.WriteUInt16LittleEndian(descriptor.AsSpan(1), (ushort)left);
        BinaryPrimitives.WriteUInt16LittleEndian(descriptor.AsSpan(3), (ushort)top);
        BinaryPrimitives.WriteUInt16LittleEndian(descriptor.AsSpan(5), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(descriptor.AsSpan(7), (ushort)height);
        descriptor[9] = (byte)((interlaced ? 0x40 : 0) | (localTable is null ? 0 : 0x80 | TableSizeBits(localTable.Length / 3)));
        return [.. descriptor, .. localTable ?? [], (byte)minCodeSize, .. SubBlocks(lzw)];
    }

    /// <summary>图形控制扩展。</summary>
    public static byte[] GraphicControl(int? transparentIndex) =>
        [0x21, 0xF9, 4, (byte)(transparentIndex is null ? 0 : 1), 0, 0, (byte)(transparentIndex ?? 0), 0];

    /// <summary>把数据切成 255 字节的子块，末尾加结束符。</summary>
    public static byte[] SubBlocks(byte[] data)
    {
        var output = new List<byte>();
        for (var i = 0; i < data.Length; i += 255)
        {
            var size = Math.Min(255, data.Length - i);
            output.Add((byte)size);
            output.AddRange(data.AsSpan(i, size));
        }

        output.Add(0);
        return [.. output];
    }

    /// <summary>
    /// 只发字面码的 LZW：清除码、每个索引一个字面码、结束码；码长按解码器的建表节奏增长，每 1000 个码重新清除一次。
    /// </summary>
    public static byte[] LiteralLzw(IReadOnlyList<byte> indices, int minCodeSize, bool clear = true, bool end = true)
    {
        var writer = new GifBitWriter();
        var clearCode = 1 << minCodeSize;
        var size = minCodeSize + 1;
        var next = clearCode + 2;
        var first = true;

        if (clear)
        {
            writer.Write(clearCode, size);
        }

        for (var i = 0; i < indices.Count; i++)
        {
            if (i > 0 && i % 1000 == 0)
            {
                writer.Write(clearCode, size);
                size = minCodeSize + 1;
                next = clearCode + 2;
                first = true;
            }

            writer.Write(indices[i], size);
            if (!first && next < 4096)
            {
                next++;
                if (next == 1 << size && size < 12)
                {
                    size++;
                }
            }

            first = false;
        }

        if (end)
        {
            writer.Write(clearCode + 1, size);
        }

        return writer.ToArray();
    }

    /// <summary>颜色表：RGB 依次排列，补齐到 2 的幂。</summary>
    public static byte[] Table(params (byte R, byte G, byte B)[] colors)
    {
        var entries = 2;
        while (entries < colors.Length)
        {
            entries *= 2;
        }

        var table = new byte[entries * 3];
        for (var i = 0; i < colors.Length; i++)
        {
            table[i * 3] = colors[i].R;
            table[(i * 3) + 1] = colors[i].G;
            table[(i * 3) + 2] = colors[i].B;
        }

        return table;
    }

    private static int TableSizeBits(int entries)
    {
        var bits = 0;
        while (2 << bits < entries)
        {
            bits++;
        }

        return bits;
    }
}
