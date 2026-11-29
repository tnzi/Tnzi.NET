using System.Buffers.Binary;
using Tnzi.Imaging.Raster.Codecs.Png;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// APNG：解出的是浏览器显示的那一帧。IDAT 属于动画时解 IDAT；IDAT 是不参与动画的默认图像时解第一个动画帧。
/// </summary>
public class PngAnimationTests
{
    private static readonly Rgba32 Red = new(255, 0, 0), Blue = new(0, 0, 255);

    private static RasterImage Decode(byte[] file) => PngDecoder.Instance.Decode(file, ImageDecodeOptions.Default, CancellationToken.None);

    internal static byte[] Ihdr(uint width, uint height, byte interlace = 0) => PngTestFiles.Chunk("IHDR", PngTestFiles.Header(width, height, interlace: interlace));

    internal static byte[] Solid(int width, int height, (byte R, byte G, byte B) color) => PngTestFiles.Zlib(PngTestFiles.RgbScanlines(width, height, (_, _) => color));

    internal static byte[] Actl(uint frames = 2) => PngTestFiles.Chunk("acTL", [0, 0, 0, (byte)frames, 0, 0, 0, 0]);

    internal static byte[] Fctl(uint sequence, uint width, uint height, uint x, uint y)
    {
        var data = new byte[26];
        BinaryPrimitives.WriteUInt32BigEndian(data, sequence);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(4), width);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(8), height);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(12), x);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(16), y);
        data[21] = 10; // 延时 0/10 秒
        return PngTestFiles.Chunk("fcTL", data);
    }

    internal static byte[] Fdat(uint sequence, ReadOnlySpan<byte> zlib)
    {
        var data = new byte[4 + zlib.Length];
        BinaryPrimitives.WriteUInt32BigEndian(data, sequence);
        zlib.CopyTo(data.AsSpan(4));
        return PngTestFiles.Chunk("fdAT", data);
    }

    internal static byte[] Iend => PngTestFiles.Chunk("IEND", []);

    /// <summary>一个 IDAT 不参与动画的 APNG（模糊测试的样本）：默认图红色，第一帧 2×3 蓝色在 (1, 1)，第二帧红色。</summary>
    internal static byte[] HiddenDefaultSample() => PngTestFiles.File(
        Ihdr(4, 5),
        Actl(),
        PngTestFiles.Chunk("IDAT", Solid(4, 5, (255, 0, 0))),
        Fctl(0, 2, 3, 1, 1),
        Fdat(1, Solid(2, 3, (0, 0, 255))),
        Fctl(2, 4, 5, 0, 0),
        Fdat(3, Solid(4, 5, (255, 0, 0))),
        Iend);

    [Fact]
    public void HiddenDefaultImage_DecodesTheFirstAnimationFrameAtItsOffset()
    {
        // 默认图像（红）不参与动画；第一帧是 2×3 的蓝色，放在 (1, 1)；第二帧（红）不能出现
        var file = HiddenDefaultSample();

        var image = Decode(file);

        (image.Width, image.Height).ShouldBe((4, 5));
        image.GetPixelSpan().ToArray().Count(p => p == Blue).ShouldBe(6);
        image.GetPixelSpan().ToArray().Count(p => p == Red).ShouldBe(0);
        image[1, 1].ShouldBe(Blue);
        image[2, 3].ShouldBe(Blue);
        image[0, 0].ShouldBe(Rgba32.Transparent);
        image[3, 4].ShouldBe(Rgba32.Transparent);
    }

    [Fact]
    public void FirstFrameSplitAcrossSeveralFdatChunks_IsReassembled()
    {
        var zlib = Solid(3, 3, (0, 0, 255));
        var half = zlib.Length / 2;
        var file = PngTestFiles.File(
            Ihdr(3, 3), Actl(1), PngTestFiles.Chunk("IDAT", Solid(3, 3, (255, 0, 0))),
            Fctl(0, 3, 3, 0, 0), Fdat(1, zlib.AsSpan(0, half)), Fdat(2, zlib.AsSpan(half)), Iend);

        Decode(file).GetPixelSpan().ToArray().ShouldAllBe(p => p == Blue);
    }

    [Fact]
    public void InterlacedFirstFrame_IsPlacedAtItsOffset()
    {
        // 帧与 IHDR 同为 Adam7；帧的行由 Adam7 的七遍组成
        var frame = PngTestFiles.RgbScanlines(1, 1, (_, _) => (0, 0, 255));
        var file = PngTestFiles.File(
            Ihdr(3, 3, interlace: 1), Actl(1), PngTestFiles.Chunk("IDAT", PngTestFiles.Zlib(new byte[200])),
            Fctl(0, 1, 1, 2, 2), Fdat(1, PngTestFiles.Zlib(frame)), Iend);

        var image = Decode(file);

        image[2, 2].ShouldBe(Blue);
        image.GetPixelSpan().ToArray().Count(p => p == Blue).ShouldBe(1);
    }

    [Fact]
    public void DefaultImageThatIsTheFirstFrame_IsDecoded()
    {
        var file = PngTestFiles.File(
            Ihdr(2, 2), Actl(), Fctl(0, 2, 2, 0, 0), PngTestFiles.Chunk("IDAT", Solid(2, 2, (255, 0, 0))),
            Fctl(1, 1, 1, 0, 0), Fdat(2, Solid(1, 1, (0, 0, 255))), Iend);

        Decode(file).GetPixelSpan().ToArray().ShouldAllBe(p => p == Red);
    }

    [Fact]
    public void AnimationControlAfterTheImageData_IsNotAnAnimation()
    {
        var file = PngTestFiles.File(
            Ihdr(2, 2), PngTestFiles.Chunk("IDAT", Solid(2, 2, (255, 0, 0))), Actl(),
            Fctl(0, 1, 1, 0, 0), Fdat(1, Solid(1, 1, (0, 0, 255))), Iend);

        Decode(file).GetPixelSpan().ToArray().ShouldAllBe(p => p == Red);
    }

    [Fact]
    public void HiddenDefaultImageWithoutAnyFrame_IsCorrupt()
    {
        var file = PngTestFiles.File(Ihdr(2, 2), Actl(), PngTestFiles.Chunk("IDAT", Solid(2, 2, (255, 0, 0))), Iend);

        Should.Throw<InvalidImageContentException>(() => Decode(file)).Message.ShouldContain("no first animation frame");
    }

    [Theory]
    [InlineData(3u, 2u, 0u, 0u)] // 比画布宽
    [InlineData(2u, 2u, 1u, 0u)] // 偏移后越出右边
    [InlineData(1u, 1u, 0u, 0xFFFF_FFFFu)] // 偏移加高度绕回
    [InlineData(0u, 1u, 0u, 0u)] // 空帧
    public void FirstFrameOutsideTheCanvas_IsCorrupt(uint width, uint height, uint x, uint y)
    {
        var file = PngTestFiles.File(
            Ihdr(2, 2), Actl(), PngTestFiles.Chunk("IDAT", Solid(2, 2, (255, 0, 0))),
            Fctl(0, width, height, x, y), Fdat(1, Solid(1, 1, (0, 0, 255))), Iend);

        Should.Throw<InvalidImageContentException>(() => Decode(file));
    }

    [Fact]
    public void FrameDataWithACorruptCrc_IsCorrupt()
    {
        var fdat = Fdat(1, Solid(2, 2, (0, 0, 255)));
        fdat[^1] ^= 0x55;
        var file = PngTestFiles.File(Ihdr(2, 2), Actl(), PngTestFiles.Chunk("IDAT", Solid(2, 2, (255, 0, 0))), Fctl(0, 2, 2, 0, 0), fdat, Iend);

        Should.Throw<InvalidImageContentException>(() => Decode(file)).Message.ShouldContain("CRC");
    }

    [Fact]
    public void FirstFrameTooShortForItsSize_IsRejectedBeforeAllocating()
    {
        // 画布与帧都是 6000×6000，fdAT 只有几个字节：deflate 的压缩比上限同样适用于帧数据
        var file = PngTestFiles.File(
            Ihdr(6000, 6000), Actl(), PngTestFiles.Chunk("IDAT", Solid(1, 1, (255, 0, 0))),
            Fctl(0, 6000, 6000, 0, 0), Fdat(1, [0x78, 0x9C, 0x03, 0x00]), Iend);

        Should.Throw<InvalidImageContentException>(() => Decode(file)).Message.ShouldContain("too few");
    }

    [Fact]
    public void SmallFirstFrameOnALargeCanvas_IsDecoded_AndOnlyThePixelLimitBoundsTheCanvas()
    {
        // 压缩数据的检查约束的是要解的那一帧（1×1），不是画布：画布按 IHDR 分配，与 GIF 同一个形状。
        // 不显示的默认图像只有一个字节也照样解（浏览器从不解它）；画布超过像素上限时在分配之前拒绝。
        var file = PngTestFiles.File(
            Ihdr(2000, 1500), Actl(1), PngTestFiles.Chunk("IDAT", [0x78]),
            Fctl(0, 1, 1, 1999, 1499), Fdat(1, Solid(1, 1, (0, 0, 255))), Iend);

        var image = Decode(file);

        (image.Width, image.Height).ShouldBe((2000, 1500));
        image[1999, 1499].ShouldBe(Blue);
        image[0, 0].ShouldBe(Rgba32.Transparent);

        var limited = new ImageDecodeOptions { MaxPixels = (2000 * 1500) - 1 };
        Should.Throw<ImageDecodeLimitExceededException>(() => PngDecoder.Instance.Decode(file, limited, CancellationToken.None));
    }
}
