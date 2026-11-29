using System.IO.Compression;

namespace Tnzi.Imaging.Raster.Codecs.Png;

/// <summary>
/// PNG 编码器：8 位、不隔行；完全不透明的图写 RGB（颜色类型 2），否则写 RGBA（颜色类型 6）。
/// </summary>
/// <remarks>
/// <para>
/// 不写任何辅助块（gAMA、sRGB、时间、文本）：本包的像素就是 8 位 sRGB，输出从不携带元数据。
/// </para>
/// <para>
/// 压缩级别 0 不滤波（反正不压缩，滤波只是白算）；其余级别每行在五种滤波里挑「字节按有符号数取绝对值之和」最小的那一种，
/// 这是规范第 12.8 节推荐的启发式，对照片与截图都比固定一种滤波压得小。
/// </para>
/// </remarks>
internal static class PngEncoder
{
    /// <summary>每个 IDAT 块最多 256 KiB：解码器（包括本包的）不必为一个块准备过大的缓冲区。</summary>
    public const int MaxDataChunkLength = 256 * 1024;

    /// <summary>最低压缩级别（不压缩）。</summary>
    public const int MinCompressionLevel = 0;

    /// <summary>最高压缩级别。</summary>
    public const int MaxCompressionLevel = 9;

    /// <summary>8 位样本。</summary>
    private const byte BitDepth = 8;

    /// <summary>滤波类型 0-4 共五种（第 9.2 节）。</summary>
    private const int FilterTypeCount = 5;

    /// <summary>签名 + IHDR + IEND 的固定开销（预估输出大小用）。</summary>
    private const int FixedOverhead = 8 + 25 + 12;

    /// <summary>每个块的长度、类型与 CRC 字段（第 5.3 节）。</summary>
    private const int ChunkOverhead = 12;

    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>
    /// 把一张图编码成 PNG 文件。
    /// </summary>
    /// <param name="image">要编码的图。</param>
    /// <param name="compressionLevel">0（不压缩）到 9（最小体积）。</param>
    /// <returns>完整的 PNG 文件字节。</returns>
    public static byte[] Encode(RasterImage image, int compressionLevel)
    {
        Check.NotNull(image);
        Check.InRange(compressionLevel, MinCompressionLevel, MaxCompressionLevel);

        var opaque = image.IsOpaque();
        var channels = opaque ? 3 : 4;
        var rowBytes = (long)image.Width * channels;
        if (rowBytes + 1 > Array.MaxLength)
        {
            throw new ArgumentException($"A {image.Width}-pixel row is too wide to encode as PNG.", nameof(image));
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, MapLevel(compressionLevel), leaveOpen: true))
        {
            WriteScanlines(image, channels, (int)rowBytes, compressionLevel > MinCompressionLevel, zlib);
        }

        var data = compressed.GetBuffer().AsSpan(0, (int)compressed.Length);
        var chunkCount = (data.Length / MaxDataChunkLength) + 1;
        using var output = new MemoryStream(FixedOverhead + data.Length + (chunkCount * ChunkOverhead));
        output.Write(Signature);

        Span<byte> header = stackalloc byte[PngHeader.Length];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)image.Width);
        BinaryPrimitives.WriteUInt32BigEndian(header[4..], (uint)image.Height);
        header[8] = BitDepth;
        header[9] = (byte)(opaque ? PngColorType.Truecolor : PngColorType.TruecolorAlpha);
        header[10] = 0; // 压缩方法 deflate
        header[11] = 0; // 滤波方法 0
        header[12] = 0; // 不隔行
        WriteChunk(output, PngChunkType.Header, header);

        // 空图不存在（RasterImage 至少 1×1），所以 zlib 流至少有头部与校验和，IDAT 至少一个
        for (var offset = 0; offset < data.Length; offset += MaxDataChunkLength)
        {
            WriteChunk(output, PngChunkType.Data, data.Slice(offset, Math.Min(MaxDataChunkLength, data.Length - offset)));
        }

        WriteChunk(output, PngChunkType.End, []);
        return output.ToArray();
    }

    /// <summary>
    /// 压缩级别 0-9 映射到 <see cref="CompressionLevel"/>：0 不压缩，1-3 最快，4-6 默认，7-9 最小。
    /// </summary>
    private static CompressionLevel MapLevel(int level) => level switch
    {
        0 => CompressionLevel.NoCompression,
        <= 3 => CompressionLevel.Fastest,
        <= 6 => CompressionLevel.Optimal,
        _ => CompressionLevel.SmallestSize
    };

    /// <summary>
    /// 逐行打包成 RGB / RGBA 字节、滤波，写进 zlib 流。
    /// </summary>
    private static void WriteScanlines(RasterImage image, int channels, int rowBytes, bool adaptiveFilter, Stream zlib)
    {
        var raw = new byte[rowBytes];
        var previous = new byte[rowBytes];
        var best = new byte[rowBytes + 1];
        var trial = new byte[rowBytes + 1];

        for (var y = 0; y < image.Height; y++)
        {
            var pixels = image.GetRowSpan(y);
            for (var x = 0; x < pixels.Length; x++)
            {
                var p = pixels[x];
                var i = x * channels;
                raw[i] = p.R;
                raw[i + 1] = p.G;
                raw[i + 2] = p.B;
                if (channels == 4)
                {
                    raw[i + 3] = p.A;
                }
            }

            if (!adaptiveFilter)
            {
                best[0] = PngFilter.None;
                raw.CopyTo(best.AsSpan(1));
            }
            else
            {
                ChooseFilter(raw, previous, channels, ref best, ref trial);
            }

            zlib.Write(best);
            (raw, previous) = (previous, raw);
        }
    }

    /// <summary>
    /// 五种滤波各试一次，把「有符号字节绝对值之和」最小的结果（含类型字节）留在 <paramref name="best"/>。
    /// </summary>
    private static void ChooseFilter(byte[] raw, byte[] previous, int stride, ref byte[] best, ref byte[] trial)
    {
        var bestScore = long.MaxValue;
        for (byte filter = 0; filter < FilterTypeCount; filter++)
        {
            trial[0] = filter;
            PngFilter.Apply(filter, raw, previous, stride, trial.AsSpan(1));

            long score = 0;
            for (var i = 1; i < trial.Length; i++)
            {
                score += Math.Abs((int)(sbyte)trial[i]);
            }

            if (score < bestScore)
            {
                bestScore = score;
                (best, trial) = (trial, best);
            }
        }
    }

    /// <summary>写一个块：长度、类型、数据、CRC（类型与数据）。</summary>
    private static void WriteChunk(Stream output, uint type, ReadOnlySpan<byte> data)
    {
        Span<byte> field = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(field, (uint)data.Length);
        output.Write(field);

        Span<byte> typeBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(typeBytes, type);
        output.Write(typeBytes);
        output.Write(data);

        BinaryPrimitives.WriteUInt32BigEndian(field, Crc32.Compute(typeBytes, data));
        output.Write(field);
    }
}
