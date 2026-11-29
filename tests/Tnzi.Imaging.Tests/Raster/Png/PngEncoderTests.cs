using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Tnzi.Imaging.Raster.Codecs.Png;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// PNG 编码器：每个压缩级别往返无损、颜色类型按是否透明选择、IDAT 分块上限、滤波选择。
/// </summary>
/// <remarks>
/// 开发时另用 libpng（ImageMagick）与 Pillow 解过编码器的输出（每个级别、不透明与透明各一张），
/// 两者解出的像素与输入逐字节相同；这里的往返测试用本包的解码器，CI 上没有那两个工具。
/// </remarks>
public class PngEncoderTests
{
    public static TheoryData<int> Levels() => [0, 1, 2, 3, 4, 5, 6, 7, 8, 9];

    /// <summary>带渐变、噪声与硬边的图，五种滤波各有用武之地。</summary>
    private static RasterImage Sample(int width, int height, bool transparent, int seed = 1)
    {
        var random = new Random(seed);
        var image = new RasterImage(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var noise = (byte)random.Next(256);
                var alpha = transparent ? (byte)((x * 255 / Math.Max(1, width - 1)) ^ (y & 1)) : (byte)255;
                image[x, y] = x < width / 3
                    ? new Rgba32((byte)(x * 3), (byte)(y * 2), (byte)(x + y), alpha)
                    : x < 2 * width / 3 ? new Rgba32(noise, (byte)(noise / 2), 200, alpha) : new Rgba32(10, 250, (byte)(y % 2 * 255), alpha);
            }
        }

        return image;
    }

    private static RasterImage Decode(byte[] file) => PngDecoder.Instance.Decode(file, ImageDecodeOptions.Default, CancellationToken.None);

    /// <summary>按顺序列出文件里的块（类型与数据）。</summary>
    private static List<(string Type, byte[] Data)> Chunks(byte[] file)
    {
        var chunks = new List<(string, byte[])>();
        for (var at = 8; at < file.Length;)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(at));
            chunks.Add((Encoding.ASCII.GetString(file, at + 4, 4), file.AsSpan(at + 8, length).ToArray()));
            at += 12 + length;
        }

        return chunks;
    }

    private static byte[] Inflate(List<(string Type, byte[] Data)> chunks)
    {
        using var compressed = new MemoryStream([.. chunks.Where(c => c.Type == "IDAT").SelectMany(c => c.Data)]);
        using var zlib = new ZLibStream(compressed, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        zlib.CopyTo(raw);
        return raw.ToArray();
    }

    [Theory]
    [MemberData(nameof(Levels))]
    public void OpaqueImage_RoundTripsExactly_AsRgb(int level)
    {
        var image = Sample(37, 23, transparent: false);

        var file = PngEncoder.Encode(image, level);

        Chunks(file)[0].Data[9].ShouldBe((byte)2);
        PngTestFiles.ToRgba(Decode(file)).ShouldBe(PngTestFiles.ToRgba(image));
    }

    [Theory]
    [MemberData(nameof(Levels))]
    public void TransparentImage_RoundTripsExactly_AsRgba(int level)
    {
        var image = Sample(41, 19, transparent: true);

        var file = PngEncoder.Encode(image, level);

        Chunks(file)[0].Data[9].ShouldBe((byte)6);
        PngTestFiles.ToRgba(Decode(file)).ShouldBe(PngTestFiles.ToRgba(image));
    }

    [Fact]
    public void SinglePixel_RoundTrips()
    {
        var image = new RasterImage(1, 1, new Rgba32(1, 2, 3, 4));

        Decode(PngEncoder.Encode(image, 6))[0, 0].ShouldBe(new Rgba32(1, 2, 3, 4));
    }

    [Fact]
    public void Output_IsAWellFormedPngWithOnlyIhdrIdatIend()
    {
        var file = PngEncoder.Encode(Sample(20, 10, transparent: false), 6);
        var chunks = Chunks(file);

        file.AsSpan(0, 8).ToArray().ShouldBe(PngTestFiles.Signature);
        chunks[0].Type.ShouldBe("IHDR");
        chunks[^1].Type.ShouldBe("IEND");
        chunks.Skip(1).SkipLast(1).ShouldAllBe(c => c.Type == "IDAT");
        var header = PngHeader.Parse(chunks[0].Data);
        header.ShouldBe(new PngHeader(20, 10, 8, PngColorType.Truecolor, Interlaced: false));
    }

    [Fact]
    public void LargeImage_IsSplitIntoIdatChunksOfAtMost256KiB()
    {
        var image = Sample(700, 500, transparent: true, seed: 7);

        var file = PngEncoder.Encode(image, 0);
        var data = Chunks(file).Where(c => c.Type == "IDAT").ToList();

        data.Count.ShouldBeGreaterThan(1);
        data.ShouldAllBe(c => c.Data.Length <= PngEncoder.MaxDataChunkLength);
        data.SkipLast(1).ShouldAllBe(c => c.Data.Length == PngEncoder.MaxDataChunkLength);
        PngTestFiles.ToRgba(Decode(file)).ShouldBe(PngTestFiles.ToRgba(image));
    }

    [Fact]
    public void LevelZero_UsesNoFilter_AndOtherLevelsChooseFiltersPerRow()
    {
        var image = Sample(60, 30, transparent: false);
        var rowLength = 1 + (60 * 3);

        var stored = Inflate(Chunks(PngEncoder.Encode(image, 0)));
        var filtered = Inflate(Chunks(PngEncoder.Encode(image, 9)));

        stored.Length.ShouldBe(30 * rowLength);
        Enumerable.Range(0, 30).ShouldAllBe(y => stored[y * rowLength] == PngFilter.None);
        var filters = Enumerable.Range(0, 30).Select(y => filtered[y * rowLength]).ToHashSet();
        filters.ShouldAllBe(f => f <= PngFilter.Paeth);
        filters.Count.ShouldBeGreaterThan(1);
    }

    [Fact]
    public void HigherLevels_CompressSmoothImagesBetterThanNoCompression()
    {
        var image = Sample(64, 64, transparent: false);

        PngEncoder.Encode(image, 9).Length.ShouldBeLessThan(PngEncoder.Encode(image, 0).Length);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10)]
    public void LevelOutOfRange_Throws(int level)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => PngEncoder.Encode(new RasterImage(1, 1), level));
    }

    [Fact]
    public void NullImage_Throws()
    {
        Should.Throw<ArgumentNullException>(() => PngEncoder.Encode(null!, 6));
    }

    [Fact]
    public void Crc32_MatchesTheKnownCheckValue()
    {
        // CRC-32/ISO-HDLC 的标准校验值：CRC("123456789") = 0xCBF43926
        Crc32.Compute("123456789"u8).ShouldBe(0xCBF43926u);
        Crc32.Compute("1234"u8, "56789"u8).ShouldBe(0xCBF43926u);
    }
}
