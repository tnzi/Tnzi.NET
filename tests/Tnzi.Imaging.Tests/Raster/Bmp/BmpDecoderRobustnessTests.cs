using System.Buffers.Binary;
using Tnzi.Imaging.Raster.Codecs.Bmp;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// BMP 解码器对恶意与损坏输入的回归测试。
/// </summary>
public class BmpDecoderRobustnessTests
{
    private const uint Rgb = 0, Rle8 = 1, Rle4 = 2, BitFields = 3;

    private static readonly byte[] FourColors = BmpTestFiles.Palette((255, 0, 0), (0, 255, 0), (0, 0, 255), (255, 255, 255));

    private static RasterImage Decode(byte[] file) => BmpDecoder.Instance.Decode(file, ImageDecodeOptions.Default, CancellationToken.None);

    private static readonly Rgba32 Red = new(255, 0, 0), Green = new(0, 255, 0), Blue = new(0, 0, 255), White = new(255, 255, 255);

    [Fact]
    public void TinyFileDeclaringAHugeSize_IsRejectedBeforeAllocating()
    {
        var file = BmpTestFiles.Info(50_000, 50_000, 32, Rgb, [], [1, 2, 3, 4]);

        BmpDecoder.Instance.Identify(file, ImageDecodeOptions.Default).Pixels.ShouldBe(2_500_000_000L);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Should.Throw<ImageDecodeLimitExceededException>(() => Decode(file));
        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(100_000);
    }

    [Fact]
    public void RleFileDeclaringAHugeSize_IsRejectedBeforeAllocating()
    {
        // RLE 不能按数据长度预判尺寸，闸门是唯一的保护
        var file = BmpTestFiles.Info(60_000, 60_000, 8, Rle8, FourColors, [0, 1], colorsUsed: 4);

        Should.Throw<ImageDecodeLimitExceededException>(() => Decode(file));
    }

    [Fact]
    public void RleDeltaJumpingOutsideTheImage_EndsDecodingWithoutWritingOutside()
    {
        // 没写到的像素是不透明黑色（Chromium 的显示）；这里的调色板里没有黑色，所以黑色只可能来自「没写到」
        // 4×3：底行写 2 个红，位移 (255, 0) 跳出行尾后再写 3 个绿（应全部丢弃），
        // 行尾，第二行写 1 个蓝，位移 (0, 200) 跳出图像顶部，之后的白色游程不得写到任何地方
        byte[] stream = [2, 0, 0, 2, 255, 0, 3, 1, 0, 0, 1, 2, 0, 2, 0, 200, 4, 3, 0, 1];
        var image = Decode(BmpTestFiles.Info(4, 3, 8, Rle8, FourColors, stream, colorsUsed: 4));

        image[0, 2].ShouldBe(Red);
        image[1, 2].ShouldBe(Red);
        image[2, 2].ShouldBe(Rgba32.Black);
        image[3, 2].ShouldBe(Rgba32.Black);
        image[0, 1].ShouldBe(Blue);
        image.GetPixelSpan().ToArray().Count(p => p == White).ShouldBe(0);
        image.GetPixelSpan().ToArray().Count(p => p == Green).ShouldBe(0);
    }

    [Fact]
    public void RleRunLongerThanTheRow_IsClippedNotWrapped()
    {
        // 3×2：底行一个 255 像素的红色游程，然后不写行尾直接再写绿色：都不能折到上一行
        byte[] stream = [255, 0, 5, 1, 0, 0, 1, 2, 0, 1];
        var image = Decode(BmpTestFiles.Info(3, 2, 8, Rle8, FourColors, stream, colorsUsed: 4));

        image[0, 1].ShouldBe(Red);
        image[2, 1].ShouldBe(Red);
        image[0, 0].ShouldBe(Blue);
        image[1, 0].ShouldBe(Rgba32.Black);
    }

    [Fact]
    public void RleAbsoluteRunLongerThanTheData_StopsAtTheEnd()
    {
        // 字面串声明 200 个像素，只给了 2 个字节
        byte[] stream = [0, 200, 1, 2];
        var image = Decode(BmpTestFiles.Info(8, 1, 8, Rle8, FourColors, stream, colorsUsed: 4));

        image[0, 0].ShouldBe(Green);
        image[1, 0].ShouldBe(Blue);
        image[2, 0].ShouldBe(Rgba32.Black);
    }

    [Fact]
    public void Rle4_AlternatesNibbles_AndPadsAbsoluteRunsToWords()
    {
        // 8×1：游程 3 个像素交替 0x12 的两个半字节；字面串 5 个像素占 3 个字节，补一个字节到偶数
        byte[] stream = [3, 0x12, 0, 5, 0x30, 0x12, 0x30, 0x00, 0, 1];
        var image = Decode(BmpTestFiles.Info(8, 1, 4, Rle4, FourColors, stream, colorsUsed: 4));

        Rgba32[] expected = [Green, Blue, Green, White, Red, Green, Blue, White];
        image.GetPixelSpan().ToArray().ShouldBe(expected);
    }

    [Fact]
    public void RleWithoutEndOfLineOrBitmap_LeavesTheRestOpaqueBlack()
    {
        var image = Decode(BmpTestFiles.Info(4, 4, 8, Rle8, FourColors, [2, 3], colorsUsed: 4));

        image[1, 3].ShouldBe(White);
        image[2, 3].ShouldBe(Rgba32.Black);
        image[0, 0].ShouldBe(Rgba32.Black);
    }

    [Fact]
    public void RleStoredTopDown_IsCorrupt()
    {
        Should.Throw<InvalidImageContentException>(() => Decode(BmpTestFiles.Info(4, -4, 8, Rle8, FourColors, [0, 1], colorsUsed: 4)));
    }

    [Fact]
    public void TruncatedPixelData_IsCorrupt()
    {
        // 4×4 24 位每行 12 字节，需要 48 字节
        var file = BmpTestFiles.Info(4, 4, 24, Rgb, [], new byte[47]);

        Should.Throw<InvalidImageContentException>(() => Decode(file)).Message.ShouldContain("needs 48");
    }

    [Fact]
    public void LastRowWithoutPadding_IsAccepted()
    {
        // 3×2 24 位：每行 9 字节补到 12；最后一行只给 9 字节
        var pixels = new byte[12 + 9];
        pixels[12] = 255; // 顶行（最后存储的一行）第一个像素的蓝色
        var image = Decode(BmpTestFiles.Info(3, 2, 24, Rgb, [], pixels));

        image[0, 0].ShouldBe(Blue);
    }

    [Theory]
    [InlineData(0u)] // 未填写（Chromium 对它画出一片黑色，而不是像素数据）
    [InlineData(1u)] // 指向文件头
    [InlineData(30u)] // 指向信息头中间
    [InlineData(10_000u)] // 越过文件末尾
    [InlineData(0xFFFF_FFFFu)]
    public void PixelOffsetOutsideTheFile_IsCorrupt(uint offset)
    {
        Should.Throw<InvalidImageContentException>(() => Decode(BmpTestFiles.Info(2, 2, 24, Rgb, [], new byte[16], pixelOffset: offset)));
    }

    [Fact]
    public void PaletteOverlappingThePixelData_IsCutAtThePixelOffset()
    {
        // 声明 4 色，但像素偏移只给调色板留了 2 项：调色板在像素偏移处截止，不会读进像素数据。
        // 像素数据因此从写进去的第 3 项开始：字节 FF 00 00 00，即索引 255（越界，黑色）与三个 0（红色）
        var file = BmpTestFiles.Info(4, 1, 8, Rgb, FourColors, [0, 1, 2, 3], colorsUsed: 4, pixelOffset: 14 + 40 + 8);
        var image = Decode(file);

        Rgba32[] expected = [Rgba32.Black, Red, Red, Red];
        image.GetPixelSpan().ToArray().ShouldBe(expected);
    }

    [Fact]
    public void ColorsUsedBeyondTheBitDepth_IsClampedToTheBitDepth()
    {
        // 1 位图声明 3 色：按 2 色算（第三项永远索引不到），像素偏移照常指在写入的 4 项调色板之后
        var image = Decode(BmpTestFiles.Info(2, 1, 1, Rgb, FourColors, [0b0100_0000, 0, 0, 0], colorsUsed: 3));

        image[0, 0].ShouldBe(Red);
        image[1, 0].ShouldBe(Green);
    }

    [Fact]
    public void Os2InfoHeader2_DecodesLikeAnInfoHeader()
    {
        var image = Decode(BmpTestFiles.Info(2, 1, 8, Rgb, FourColors, [1, 2, 0, 0], colorsUsed: 4, headerSize: 64));

        image[0, 0].ShouldBe(Green);
        image[1, 0].ShouldBe(Blue);
    }

    [Theory]
    [InlineData(3u)] // Huffman 1D
    [InlineData(4u)] // RLE24
    [InlineData(6u)]
    public void Os2CompressionsWithoutAWindowsEquivalent_AreUnknown(uint compression)
    {
        Should.Throw<UnknownImageFormatException>(() => Decode(BmpTestFiles.Info(2, 1, 24, compression, [], new byte[8], masks: new byte[16], headerSize: 64)));
    }

    [Theory]
    [InlineData(16u)] // OS/2 2.x 短头
    [InlineData(41u)]
    [InlineData(0xFFFF_FFFFu)]
    public void UnsupportedHeaderSize_IsUnknown(uint headerSize)
    {
        var file = BmpTestFiles.Info(2, 2, 24, Rgb, [], new byte[16]);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(14), headerSize);

        Should.Throw<UnknownImageFormatException>(() => Decode(file));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(64)]
    public void UnsupportedBitCount_IsUnknown(ushort bitCount)
    {
        Should.Throw<UnknownImageFormatException>(() => Decode(BmpTestFiles.Info(2, 2, bitCount, Rgb, [], new byte[64])));
    }

    [Theory]
    [InlineData(4u)] // BI_JPEG
    [InlineData(5u)] // BI_PNG
    [InlineData(11u)] // BI_CMYK
    [InlineData(0x8000_0000u)]
    public void UnsupportedCompression_IsUnknown(uint compression)
    {
        Should.Throw<UnknownImageFormatException>(() => Decode(BmpTestFiles.Info(2, 2, 24, compression, [], new byte[16])));
    }

    [Theory]
    [InlineData(24, Rle8)]
    [InlineData(8, Rle4)]
    [InlineData(24, BitFields)]
    [InlineData(8, BitFields)]
    public void CompressionThatDoesNotFitTheBitCount_IsCorrupt(ushort bitCount, uint compression)
    {
        Should.Throw<InvalidImageContentException>(() => Decode(BmpTestFiles.Info(2, 2, bitCount, compression, [], new byte[64], masks: new byte[12])));
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(-3, 2)]
    [InlineData(2, 0)]
    [InlineData(2, int.MinValue)]
    public void IllegalSize_IsCorrupt(int width, int height)
    {
        Should.Throw<InvalidImageContentException>(() => Decode(BmpTestFiles.Info(width, height, 24, Rgb, [], new byte[16])));
        Should.Throw<InvalidImageContentException>(() => BmpDecoder.Instance.Identify(BmpTestFiles.Info(width, height, 24, Rgb, [], new byte[16]), ImageDecodeOptions.Default));
    }

    [Fact]
    public void NonContiguousChannelMask_IsCorrupt()
    {
        Should.Throw<InvalidImageContentException>(() => Decode(BmpTestFiles.Info(2, 2, 16, BitFields, [], new byte[8], masks: Masks(0x0A0A, 0x03E0, 0x001F))));
    }

    [Fact]
    public void OverlappingChannelMasks_AreCorrupt()
    {
        Should.Throw<InvalidImageContentException>(() => Decode(BmpTestFiles.Info(2, 2, 16, BitFields, [], new byte[8], masks: Masks(0x7C00, 0x07E0, 0x001F)))).Message.ShouldContain("overlap");
    }

    [Fact]
    public void MaskBitsOutsideThePixel_AreTrimmed()
    {
        // 16 位像素的红色掩码写成 0x1F800：超出 16 位的那一位裁掉，剩下 0xF800（5 位）
        var image = Decode(BmpTestFiles.Info(1, 1, 16, BitFields, [], [0x00, 0xF8, 0, 0], masks: Masks(0x1_F800, 0x07E0, 0x001F)));

        image[0, 0].ShouldBe(new Rgba32(255, 0, 0));
    }

    [Fact]
    public void MasksWiderThan8Bits_KeepTheirTop8Bits()
    {
        // 32 位 10-10-10：红 0x3FF -> 255，绿 0x201 -> 0x80，蓝 0x0FF -> 0x3F
        var masks = Masks(0x3FF0_0000, 0x000F_FC00, 0x0000_03FF);
        var pixel = BitConverter.GetBytes((0x3FFu << 20) | (0x201u << 10) | 0x0FFu);
        var image = Decode(BmpTestFiles.Info(1, 1, 32, BitFields, [], pixel, masks: masks));

        image[0, 0].ShouldBe(new Rgba32(255, 0x80, 0x3F));
    }

    [Fact]
    public void AlphaMaskInAV4Header_AppliesEvenWithoutBitfields()
    {
        var file = V4Rgb32([0x10, 0x20, 0x30, 0x80, 0x40, 0x50, 0x60, 0x00]);

        var image = Decode(file);

        image[0, 0].ShouldBe(new Rgba32(0x30, 0x20, 0x10, 0x80));
        image[1, 0].A.ShouldBe((byte)0);
    }

    [Fact]
    public void AlphaChannelThatIsZeroEverywhere_IsFullyTransparent_AsChromiumShowsIt()
    {
        var image = Decode(V4Rgb32([0x10, 0x20, 0x30, 0x00, 0x40, 0x50, 0x60, 0x00]));

        image[0, 0].ShouldBe(new Rgba32(0x30, 0x20, 0x10, 0));
        image[1, 0].ShouldBe(new Rgba32(0x60, 0x50, 0x40, 0));
    }

    /// <summary>108 字节 V4 头、32 位 BI_RGB、2×1，头里的 alpha 掩码是 0xFF000000。</summary>
    private static byte[] V4Rgb32(byte[] pixels)
    {
        var file = BmpTestFiles.Info(2, 1, 32, Rgb, [], pixels, headerSize: 108);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(14 + 40 + 12), 0xFF00_0000);
        return file;
    }

    private static byte[] Masks(uint red, uint green, uint blue)
    {
        var masks = new byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(masks, red);
        BinaryPrimitives.WriteUInt32LittleEndian(masks.AsSpan(4), green);
        BinaryPrimitives.WriteUInt32LittleEndian(masks.AsSpan(8), blue);
        return masks;
    }

    [Fact]
    public void MasksMissingAfterTheHeader_AreCorrupt()
    {
        // BI_BITFIELDS 需要 40 字节头之后再有 12 字节掩码，文件在那之前就结束了
        var file = BmpTestFiles.Info(1, 1, 16, BitFields, [], []);

        Should.Throw<InvalidImageContentException>(() => Decode(file));
    }

    [Fact]
    public void ZeroMasks_GiveBlackOpaquePixels()
    {
        var image = Decode(BmpTestFiles.Info(1, 1, 32, BitFields, [], [0xFF, 0xFF, 0xFF, 0xFF], masks: new byte[12]));

        image[0, 0].ShouldBe(Rgba32.Black);
    }

    [Fact]
    public void TruncatedHeaders_AreCorrupt()
    {
        var file = BmpTestFiles.Info(2, 2, 24, Rgb, [], new byte[16]);

        Should.Throw<InvalidImageContentException>(() => Decode(file[..16]));
        Should.Throw<InvalidImageContentException>(() => Decode(file[..40]));
    }

    [Fact]
    public void NotABmp_IsUnknown()
    {
        Should.Throw<UnknownImageFormatException>(() => Decode("GIF89a"u8.ToArray()));
        Should.Throw<UnknownImageFormatException>(() => Decode([]));
    }

    [Fact]
    public void CancelledToken_StopsDecoding()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Should.Throw<OperationCanceledException>(() => BmpDecoder.Instance.Decode(BmpTestFiles.Info(2, 2, 24, Rgb, [], new byte[16]), ImageDecodeOptions.Default, cancelled.Token));
    }
}
