using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using Tnzi.Imaging.Raster.Codecs.Png;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// PNG 解码器对恶意与损坏输入的回归测试：每一条对应一类真实的攻击或一条规范规则。
/// </summary>
public class PngDecoderRobustnessTests
{
    private static readonly PngDecoder Decoder = PngDecoder.Instance;

    private static RasterImage Decode(byte[] file, ImageDecodeOptions? options = null) =>
        Decoder.Decode(file, options ?? ImageDecodeOptions.Default, CancellationToken.None);

    private static byte[] Ihdr(uint width, uint height, byte bitDepth = 8, byte colorType = 2, byte interlace = 0) =>
        PngTestFiles.Chunk("IHDR", PngTestFiles.Header(width, height, bitDepth, colorType, interlace));

    private static byte[] Iend => PngTestFiles.Chunk("IEND", []);

    private static byte[] Idat(byte[] raw) => PngTestFiles.Chunk("IDAT", PngTestFiles.Zlib(raw));

    private static byte[] Gradient(int width, int height) => PngTestFiles.RgbScanlines(width, height, (x, y) => ((byte)(x * 7), (byte)(y * 5), (byte)(x + y)));

    [Fact]
    public void TinyFileDeclaringFiftyThousandSquared_IsRejectedBeforeAllocating()
    {
        // 50000×50000 RGBA 的像素缓冲区是 10 GB；文件只有几十个字节。
        var file = PngTestFiles.File(Ihdr(50_000, 50_000, colorType: 6), Idat([0, 0, 0, 0, 0]), Iend);
        file.Length.ShouldBeLessThan(100);

        Decoder.Identify(file, ImageDecodeOptions.Default).Pixels.ShouldBe(2_500_000_000L);

        var before = GC.GetAllocatedBytesForCurrentThread();
        Should.Throw<ImageDecodeLimitExceededException>(() => Decode(file));
        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(1_000_000);
    }

    [Theory]
    [InlineData(6324u, 6324u, 6, 8, 0)] // 4000 万像素 RGBA，像素缓冲区 152 MiB
    [InlineData(6324u, 6324u, 0, 8, 1)] // 同样大小的灰度 Adam7
    [InlineData(40_000u, 1_000u, 6, 16, 0)] // 16 位 RGBA
    public void ImageDataTooShortForTheDeclaredSize_IsRejectedBeforeAllocating(uint width, uint height, byte colorType, byte bitDepth, byte interlace)
    {
        // 11 字节的 IDAT 按 deflate 的最大压缩比 1032:1 也解不出那么多扫描行：不必先分配像素缓冲区再发现数据不够
        var file = PngTestFiles.File(Ihdr(width, height, bitDepth, colorType, interlace), Idat([0, 0, 0, 0]), Iend);

        var before = GC.GetAllocatedBytesForCurrentThread();
        Should.Throw<InvalidImageContentException>(() => Decode(file)).Message.ShouldContain("too few");
        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(1_000_000);
    }

    [Theory]
    [InlineData(6, 16, 0)]
    [InlineData(6, 16, 1)]
    [InlineData(2, 8, 0)]
    public void RowWiderThan64MiB_IsRejectedAsOverTheLimit_EvenWithoutAPixelLimit(byte colorType, byte bitDepth, byte interlace)
    {
        // 40000000×1：像素数正好在默认上限之内，但两个行缓冲区各 120-320 MB，比像素缓冲区还大
        var file = PngTestFiles.File(Ihdr(40_000_000, 1, bitDepth, colorType, interlace), Idat([0, 0, 0, 0]), Iend);

        foreach (var options in new[] { ImageDecodeOptions.Default, new ImageDecodeOptions { MaxPixels = 0 } })
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            Should.Throw<ImageDecodeLimitExceededException>(() => Decoder.Decode(file, options, CancellationToken.None));
            (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(1_000_000);
        }
    }

    [Fact]
    public void RowWiderThan64MiB_ReportsTheRowLimit_NotThePixelLimit()
    {
        // 20000000×2 RGBA 是 4000 万像素，没超默认的像素上限；超的是单行 8000 万字节。
        // 消息若写成「超过某某像素上限」，那个数字既不是配置的上限，也不是这张图被拒的原因。
        var file = PngTestFiles.File(Ihdr(20_000_000, 2, colorType: 6), Idat([0, 0, 0, 0]), Iend);

        var ex = Should.Throw<ImageDecodeLimitExceededException>(() => Decode(file));

        ex.Message.ShouldContain("row");
        ex.Message.ShouldContain("80000000");
        ex.Message.ShouldContain("67108864");
        ex.Message.ShouldNotContain("pixel decode limit");
        ex.Limit.ShouldBeNull();
        ex.Width.ShouldBe(20_000_000);
        ex.Height.ShouldBe(2);
    }

    [Fact]
    public void HighlyCompressibleImage_IsNotMistakenForTruncatedData()
    {
        // 全黑图接近 deflate 的极限压缩比，不能被「数据太短」的预检误伤
        var image = new RasterImage(3000, 2000, Rgba32.Black);
        var file = PngEncoder.Encode(image, 9);

        Decode(file)[2999, 1999].ShouldBe(Rgba32.Black);
    }

    [Fact]
    public void IdatInflatingFarBeyondTheImage_StopsAtTheExpectedSize()
    {
        // 解压炸弹：需要 16×16×3 + 16 = 784 个字节，后面再跟 64 MB 的零，压缩后只有几十 KB。
        var raw = Gradient(16, 16);
        var bomb = new byte[raw.Length + (64 * 1024 * 1024)];
        raw.CopyTo(bomb, 0);
        var file = PngTestFiles.File(Ihdr(16, 16), PngTestFiles.Chunk("IDAT", PngTestFiles.Zlib(bomb)), Iend);
        file.Length.ShouldBeLessThan(200_000);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        var image = Decode(file);
        watch.Stop();

        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(2 * file.Length + 1_000_000);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(20));
        image[3, 2].ShouldBe(new Rgba32(21, 10, 5));
    }

    [Fact]
    public void SecondIhdr_IsRejected()
    {
        // 第二个 IHDR 可以在中途换掉尺寸，让按旧尺寸分配的缓冲区与新的行长对不上
        var file = PngTestFiles.File(Ihdr(4, 4), Ihdr(4000, 4000), Idat(Gradient(4, 4)), Iend);

        Should.Throw<InvalidImageContentException>(() => Decode(file)).Message.ShouldContain("more than one IHDR");
    }

    [Fact]
    public void SecondIhdrAfterTheImageData_IsRejected()
    {
        var file = PngTestFiles.File(Ihdr(4, 4), Idat(Gradient(4, 4)), Ihdr(4, 4), Iend);

        Should.Throw<InvalidImageContentException>(() => Decode(file));
    }

    [Fact]
    public void IhdrThatIsNotFirst_IsRejected()
    {
        var file = PngTestFiles.File(PngTestFiles.Chunk("tEXt", "a\0b"u8), Ihdr(4, 4), Idat(Gradient(4, 4)), Iend);

        Should.Throw<InvalidImageContentException>(() => Decode(file));
        Should.Throw<InvalidImageContentException>(() => Decoder.Identify(file, ImageDecodeOptions.Default));
    }

    [Theory]
    [InlineData(0x0000_1000u)]
    [InlineData(0x7FFF_FFFFu)]
    [InlineData(0x8000_0000u)]
    [InlineData(0xFFFF_FFFFu)]
    public void ChunkLengthRunningPastTheEnd_IsRejected(uint declaredLength)
    {
        var file = PngTestFiles.File(Ihdr(4, 4), Idat(Gradient(4, 4)), Iend);
        var idatOffset = 8 + 25;
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(idatOffset), declaredLength);

        Should.Throw<InvalidImageContentException>(() => Decode(file)).Message.ShouldContain("remain in the file");
    }

    [Theory]
    [InlineData("IHDR")]
    [InlineData("PLTE")]
    [InlineData("IDAT")]
    [InlineData("IEND")]
    public void CorruptCrcOnACriticalChunk_IsRejected(string type)
    {
        var palette = PngTestFiles.Chunk("PLTE", [10, 20, 30, 40, 50, 60]);
        var file = PngTestFiles.File(Ihdr(4, 4, bitDepth: 1, colorType: 3), palette, Idat(new byte[4 * 2]), Iend);
        var at = file.AsSpan().IndexOf(Encoding.ASCII.GetBytes(type));
        var length = (int)BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(at - 4));
        file[at + 4 + length] ^= 0x01;

        Should.Throw<InvalidImageContentException>(() => Decode(file)).Message.ShouldContain("CRC");
    }

    [Fact]
    public void CorruptCrcOnAnAncillaryChunk_IsIgnored()
    {
        var text = PngTestFiles.Chunk("tEXt", "Comment\0hello"u8);
        text[^1] ^= 0xFF;
        var file = PngTestFiles.File(Ihdr(4, 4), text, Idat(Gradient(4, 4)), Iend);

        Decode(file)[1, 1].ShouldBe(new Rgba32(7, 5, 2));
    }

    [Fact]
    public void ImageDataEndingBeforeTheLastRow_IsCorrupt()
    {
        var raw = Gradient(8, 8);
        var file = PngTestFiles.File(Ihdr(8, 8), Idat(raw[..^5]), Iend);

        Should.Throw<InvalidImageContentException>(() => Decode(file)).Message.ShouldContain("ends before");
    }

    [Fact]
    public void ImageDataThatIsNotZlib_IsCorrupt()
    {
        var file = PngTestFiles.File(Ihdr(4, 4), PngTestFiles.Chunk("IDAT", [0x12, 0x34, 0x56, 0x78, 0x9A]), Iend);

        Should.Throw<InvalidImageContentException>(() => Decode(file));
    }

    [Fact]
    public void ZlibStreamRequiringAPresetDictionary_IsCorrupt()
    {
        // zlib 头 78 BB：FDICT 置位，后跟 4 字节字典标识；PNG 不允许预置字典，底层库对此报的是 IOException 一类
        byte[] data = [0x78, 0xBB, 0x01, 0x02, 0x03, 0x04, 0x63, 0x00, 0x00];
        var file = PngTestFiles.File(Ihdr(4, 4), PngTestFiles.Chunk("IDAT", data), Iend);

        Should.Throw<InvalidImageContentException>(() => Decode(file));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(255)]
    public void UndefinedFilterType_IsCorrupt(byte filter)
    {
        var raw = Gradient(4, 4);
        raw[1 + 12] = filter; // 第二行的滤波类型字节

        Should.Throw<InvalidImageContentException>(() => Decode(PngTestFiles.File(Ihdr(4, 4), Idat(raw), Iend))).Message.ShouldContain("filter type");
    }

    [Fact]
    public void ImageDataSplitIntoManyChunks_DecodesTheSame()
    {
        var compressed = PngTestFiles.Zlib(Gradient(9, 7));
        var chunks = new List<byte[]> { Ihdr(9, 7) };
        for (var i = 0; i < compressed.Length; i += 3)
        {
            chunks.Add(PngTestFiles.Chunk("IDAT", compressed.AsSpan(i, Math.Min(3, compressed.Length - i))));
        }

        chunks.Add(Iend);
        var split = Decode(PngTestFiles.File([.. chunks]));
        var whole = Decode(PngTestFiles.File(Ihdr(9, 7), Idat(Gradient(9, 7)), Iend));

        PngTestFiles.ToRgba(split).ShouldBe(PngTestFiles.ToRgba(whole));
    }

    [Fact]
    public void ImageDataChunksThatAreNotConsecutive_AreRejected()
    {
        var compressed = PngTestFiles.Zlib(Gradient(4, 4));
        var half = compressed.Length / 2;
        var file = PngTestFiles.File(
            Ihdr(4, 4),
            PngTestFiles.Chunk("IDAT", compressed.AsSpan(0, half)),
            PngTestFiles.Chunk("tEXt", "a\0b"u8),
            PngTestFiles.Chunk("IDAT", compressed.AsSpan(half)),
            Iend);

        Should.Throw<InvalidImageContentException>(() => Decode(file)).Message.ShouldContain("not consecutive");
    }

    [Fact]
    public void MissingIend_WithCompleteImageData_Decodes()
    {
        // libpng 与浏览器都照常显示；末尾被截断的辅助块同样不影响已经完整的图像数据
        Decode(PngTestFiles.File(Ihdr(4, 4), Idat(Gradient(4, 4))))[1, 1].ShouldBe(new Rgba32(7, 5, 2));
        Decode(PngTestFiles.File(Ihdr(4, 4), Idat(Gradient(4, 4)), PngTestFiles.Chunk("tEXt", "Comment\0cut"u8)[..10]))[1, 1].ShouldBe(new Rgba32(7, 5, 2));
    }

    [Fact]
    public void MissingIend_WithIncompleteImageData_IsCorrupt()
    {
        var raw = Gradient(8, 8);

        Should.Throw<InvalidImageContentException>(() => Decode(PngTestFiles.File(Ihdr(8, 8), Idat(raw[..^5]))));
    }

    [Fact]
    public void FileCutInsideTheImageData_IsCorrupt()
    {
        var file = PngTestFiles.File(Ihdr(8, 8), Idat(Gradient(8, 8)));

        Should.Throw<InvalidImageContentException>(() => Decode(file[..^6]));
    }

    [Fact]
    public void FileEndingBeforeTheImageData_IsCorrupt()
    {
        Should.Throw<InvalidImageContentException>(() => Decode(PngTestFiles.File(Ihdr(4, 4), PngTestFiles.Chunk("tEXt", "a\0b"u8))));
    }

    [Fact]
    public void UnknownCriticalChunk_IsUnsupported()
    {
        var file = PngTestFiles.File(Ihdr(4, 4), PngTestFiles.Chunk("CgBI", [0, 0, 0, 0]), Idat(Gradient(4, 4)), Iend);

        Should.Throw<UnknownImageFormatException>(() => Decode(file));
    }

    [Fact]
    public void ChunkTypeThatIsNotLetters_IsCorrupt()
    {
        var file = PngTestFiles.File(Ihdr(4, 4), PngTestFiles.Chunk("t3Xt", "a"u8), Idat(Gradient(4, 4)), Iend);

        Should.Throw<InvalidImageContentException>(() => Decode(file));
    }

    [Theory]
    [InlineData(0u, 4u, 8, 2, 0)] // 宽度 0
    [InlineData(4u, 0x8000_0000u, 8, 2, 0)] // 高度超过 2^31-1
    [InlineData(4u, 4u, 16, 3, 0)] // 索引图不允许 16 位
    [InlineData(4u, 4u, 4, 2, 0)] // RGB 不允许 4 位
    [InlineData(4u, 4u, 8, 4, 2)] // 隔行方式 2 未定义
    public void IllegalHeader_IsRejected(uint width, uint height, byte bitDepth, byte colorType, byte interlace)
    {
        var file = PngTestFiles.File(Ihdr(width, height, bitDepth, colorType, interlace), Idat([0]), Iend);

        Should.Throw<InvalidImageContentException>(() => Decode(file));
        Should.Throw<InvalidImageContentException>(() => Decoder.Identify(file, ImageDecodeOptions.Default));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    public void UndefinedCompressionOrFilterMethod_IsRejected(byte compression, byte filter)
    {
        var header = PngTestFiles.Chunk("IHDR", PngTestFiles.Header(4, 4, compression: compression, filter: filter));

        Should.Throw<InvalidImageContentException>(() => Decode(PngTestFiles.File(header, Idat(Gradient(4, 4)), Iend)));
    }

    [Fact]
    public void IndexedImageWithoutPalette_IsCorrupt()
    {
        Should.Throw<InvalidImageContentException>(() => Decode(PngTestFiles.File(Ihdr(4, 4, colorType: 3), Idat(new byte[4 * 5]), Iend)));
    }

    [Fact]
    public void PaletteInAGrayscaleImage_IsIgnored()
    {
        var file = PngTestFiles.File(Ihdr(4, 1, colorType: 0), PngTestFiles.Chunk("PLTE", [1, 2, 3]), Idat([0, 9, 9, 9, 9]), Iend);

        Decode(file)[0, 0].ShouldBe(new Rgba32(9, 9, 9));
    }

    [Theory]
    [InlineData(4)] // 不是 3 的倍数
    [InlineData(900)] // 超过 256 项
    [InlineData(0)]
    public void MalformedSuggestedPaletteInATruecolorImage_IsIgnored(int length)
    {
        var file = PngTestFiles.File(Ihdr(4, 4), PngTestFiles.Chunk("PLTE", new byte[length]), Idat(Gradient(4, 4)), Iend);

        Decode(file)[1, 1].ShouldBe(new Rgba32(7, 5, 2));
    }

    [Fact]
    public void PaletteLargerThanTheBitDepthCanAddress_IsTruncated()
    {
        // 1 位索引图配 256 项调色板：只有前两项可能被用到
        byte[] palette = [.. Enumerable.Range(0, 256).SelectMany(i => new[] { (byte)i, (byte)(255 - i), (byte)7 })];
        var file = PngTestFiles.File(Ihdr(2, 1, bitDepth: 1, colorType: 3), PngTestFiles.Chunk("PLTE", palette), Idat([0, 0b0100_0000]), Iend);

        var image = Decode(file);

        image[0, 0].ShouldBe(new Rgba32(0, 255, 7));
        image[1, 0].ShouldBe(new Rgba32(1, 254, 7));
    }

    [Fact]
    public void DuplicatePaletteInAnIndexedImage_IsCorrupt()
    {
        var palette = PngTestFiles.Chunk("PLTE", [1, 2, 3]);
        var file = PngTestFiles.File(Ihdr(4, 1, bitDepth: 1, colorType: 3), palette, palette, Idat([0, 0]), Iend);

        Should.Throw<InvalidImageContentException>(() => Decode(file)).Message.ShouldContain("more than one PLTE");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(3 * 257)]
    public void PaletteWithAnIllegalLength_IsCorrupt(int length)
    {
        var file = PngTestFiles.File(Ihdr(4, 4, colorType: 3), PngTestFiles.Chunk("PLTE", new byte[length]), Idat(new byte[4 * 5]), Iend);

        Should.Throw<InvalidImageContentException>(() => Decode(file));
    }

    [Fact]
    public void PaletteAfterTheImageData_IsIgnoredForTruecolor_AndCorruptForIndexed()
    {
        var truecolor = PngTestFiles.File(Ihdr(4, 4, colorType: 2), Idat(Gradient(4, 4)), PngTestFiles.Chunk("PLTE", [1, 2, 3]), Iend);
        var indexed = PngTestFiles.File(Ihdr(4, 1, bitDepth: 1, colorType: 3), Idat([0, 0]), PngTestFiles.Chunk("PLTE", [1, 2, 3]), Iend);

        Decode(truecolor)[1, 1].ShouldBe(new Rgba32(7, 5, 2));
        Should.Throw<InvalidImageContentException>(() => Decode(indexed));
    }

    [Fact]
    public void IndexPastThePalette_RepeatsTheLastEntry_AsChromiumShowsIt()
    {
        // 两项调色板（第二项半透明），像素索引 0、1、2、255
        var palette = PngTestFiles.Chunk("PLTE", [255, 0, 0, 0, 255, 0]);
        var transparency = PngTestFiles.Chunk("tRNS", [255, 128]);
        var file = PngTestFiles.File(Ihdr(4, 1, colorType: 3), palette, transparency, Idat([0, 0, 1, 2, 255]), Iend);

        var image = Decode(file);

        image[0, 0].ShouldBe(new Rgba32(255, 0, 0));
        image[1, 0].ShouldBe(new Rgba32(0, 255, 0, 128));
        image[2, 0].ShouldBe(new Rgba32(0, 255, 0, 128));
        image[3, 0].ShouldBe(new Rgba32(0, 255, 0, 128));
    }

    [Fact]
    public void PaletteTransparencyLongerThanThePalette_IsTruncatedToThePalette()
    {
        var palette = PngTestFiles.Chunk("PLTE", [255, 0, 0, 0, 255, 0]);
        var transparency = PngTestFiles.Chunk("tRNS", [10, 20, 30, 40]);
        var image = Decode(PngTestFiles.File(Ihdr(2, 1, colorType: 3), palette, transparency, Idat([0, 0, 1]), Iend));

        image[0, 0].ShouldBe(new Rgba32(255, 0, 0, 10));
        image[1, 0].ShouldBe(new Rgba32(0, 255, 0, 20));
    }

    [Fact]
    public void TransparencyOutOfPlace_IsIgnored()
    {
        // tRNS 出现在 IDAT 之后：规范不允许，按辅助块的惯例忽略
        var transparency = PngTestFiles.Chunk("tRNS", [0, 7, 0, 5, 0, 2]);
        var file = PngTestFiles.File(Ihdr(4, 4), Idat(Gradient(4, 4)), transparency, Iend);

        Decode(file)[1, 1].ShouldBe(new Rgba32(7, 5, 2));
    }

    [Fact]
    public void RgbTransparencyKey_MakesMatchingPixelsTransparent()
    {
        var transparency = PngTestFiles.Chunk("tRNS", [0, 7, 0, 5, 0, 2]);
        var image = Decode(PngTestFiles.File(Ihdr(4, 4), transparency, Idat(Gradient(4, 4)), Iend));

        image[1, 1].ShouldBe(new Rgba32(7, 5, 2, 0));
        image[2, 1].A.ShouldBe((byte)255);
    }

    [Fact]
    public void AnimatedPng_DecodesTheDefaultImage()
    {
        var actl = PngTestFiles.Chunk("acTL", [0, 0, 0, 2, 0, 0, 0, 0]);
        var fctl = PngTestFiles.Chunk("fcTL", new byte[26]);
        var fdat = PngTestFiles.Chunk("fdAT", [0, 0, 0, 1, 0xDE, 0xAD, 0xBE, 0xEF]);
        var file = PngTestFiles.File(Ihdr(4, 4), actl, fctl, Idat(Gradient(4, 4)), fctl, fdat, Iend);

        Decode(file)[3, 3].ShouldBe(new Rgba32(21, 15, 6));
    }

    [Fact]
    public void Identify_ReadsOnlyTheHeader()
    {
        // 签名 + IHDR，后面什么都没有：Identify 照样给出尺寸，Decode 报截断
        var file = PngTestFiles.File(Ihdr(123, 45));

        var info = Decoder.Identify(file, ImageDecodeOptions.Default);

        (info.Width, info.Height).ShouldBe((123, 45));
        Should.Throw<InvalidImageContentException>(() => Decode(file));
    }

    [Fact]
    public void CancelledToken_StopsDecoding()
    {
        var file = PngTestFiles.File(Ihdr(4, 4), Idat(Gradient(4, 4)), Iend);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Should.Throw<OperationCanceledException>(() => Decoder.Decode(file, ImageDecodeOptions.Default, cancelled.Token));
    }

    [Fact]
    public void ImageDataAfterIend_IsIgnored()
    {
        var file = PngTestFiles.File(Ihdr(4, 4), Idat(Gradient(4, 4)), Iend, [0xFF, 0xFF, 0xFF, 0xFF, 0x00]);

        Decode(file).Width.ShouldBe(4);
    }
}
