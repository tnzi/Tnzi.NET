using System.Buffers.Binary;
using Tnzi.Imaging.Raster.Codecs.WebP;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 手工拼 VP8L 码流与 WebP 文件（回归测试用：构造合法编码器永远不会产出的恶意结构）。
/// </summary>
internal static class Vp8LStreamBuilder
{
    /// <summary>主图绿色字母表（不带颜色缓存）。</summary>
    public const int GreenAlphabet = 256 + 24;

    /// <summary>一个完整的简单无损文件：RIFF 头、VP8L 块头、5 字节 VP8L 头与 <paramref name="body"/> 写出的码流。</summary>
    public static byte[] LosslessFile(int width, int height, Action<Vp8LBitWriter> body)
    {
        var writer = new Vp8LBitWriter();
        writer.WriteBits(Vp8LDecoder.Signature, 8);
        writer.WriteBits((uint)(width - 1), 14);
        writer.WriteBits((uint)(height - 1), 14);
        writer.WriteBits(0, 1);
        writer.WriteBits(0, 3);
        body(writer);
        return Riff(Chunk("VP8L", writer.ToArray()));
    }

    /// <summary>只有码流、没有 VP8L 头（ALPH 的无损压缩就是这种）。</summary>
    public static byte[] Headerless(Action<Vp8LBitWriter> body)
    {
        var writer = new Vp8LBitWriter();
        body(writer);
        return writer.ToArray();
    }

    /// <summary>一个 RIFF 块（内容按偶数补齐）。</summary>
    public static byte[] Chunk(string fourCC, byte[] payload)
    {
        var chunk = new byte[8 + payload.Length + (payload.Length & 1)];
        for (var i = 0; i < 4; i++)
        {
            chunk[i] = (byte)fourCC[i];
        }

        BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(4), (uint)payload.Length);
        payload.CopyTo(chunk, 8);
        return chunk;
    }

    /// <summary>用若干块拼一个 WebP 文件。</summary>
    public static byte[] Riff(params byte[][] chunks)
    {
        var body = chunks.SelectMany(c => c).ToArray();
        var file = new byte[12 + body.Length];
        "RIFF"u8.CopyTo(file);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), (uint)(4 + body.Length));
        "WEBP"u8.CopyTo(file.AsSpan(8));
        body.CopyTo(file, 12);
        return file;
    }

    /// <summary>VP8X 块：标志与画布尺寸。</summary>
    public static byte[] Vp8X(int width, int height, byte flags)
    {
        var payload = new byte[10];
        payload[0] = flags;
        WriteUInt24(payload.AsSpan(4), width - 1);
        WriteUInt24(payload.AsSpan(7), height - 1);
        return Chunk("VP8X", payload);
    }

    /// <summary>写 24 位小端整数。</summary>
    public static void WriteUInt24(Span<byte> destination, int value)
    {
        destination[0] = (byte)value;
        destination[1] = (byte)(value >> 8);
        destination[2] = (byte)(value >> 16);
    }

    /// <summary>只有一个符号的简单码（数据里不占位）。</summary>
    public static void WriteSingleSymbolCode(Vp8LBitWriter writer, int symbol)
    {
        writer.WriteBits(1, 1);
        writer.WriteBits(0, 1);
        writer.WriteBits(1, 1);
        writer.WriteBits((uint)symbol, 8);
    }

    /// <summary>用给定的几个符号（等频率）建码并写出，返回码以便写数据。</summary>
    public static Vp8LHuffmanCode WriteCode(Vp8LBitWriter writer, int alphabetSize, params int[] symbols)
    {
        var histogram = new long[alphabetSize];
        foreach (var symbol in symbols)
        {
            histogram[symbol]++;
        }

        var code = Vp8LHuffmanCode.FromHistogram(histogram, 15);
        Vp8LPrefixCodeWriter.Write(writer, code);
        return code;
    }

    /// <summary>
    /// 一幅每个像素都是 <paramref name="argb"/> 的熵编码图像：五个单符号码，像素数据不占位。
    /// </summary>
    public static void WriteConstantImage(Vp8LBitWriter writer, uint argb, bool isMain)
    {
        writer.WriteBits(0, 1);
        if (isMain)
        {
            writer.WriteBits(0, 1);
        }

        WriteSingleSymbolCode(writer, (int)((argb >> 8) & 0xFF));
        WriteSingleSymbolCode(writer, (int)((argb >> 16) & 0xFF));
        WriteSingleSymbolCode(writer, (int)(argb & 0xFF));
        WriteSingleSymbolCode(writer, (int)(argb >> 24));
        WriteSingleSymbolCode(writer, 0);
    }
}
