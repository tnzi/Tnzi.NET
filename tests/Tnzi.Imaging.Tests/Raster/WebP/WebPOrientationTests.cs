using System.Buffers.Binary;
using Tnzi.Imaging.Raster.Codecs;
using Tnzi.Imaging.Raster.Codecs.WebP;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// WebP 不按 EXIF 方向转图（与 Chromium、Firefox 的显示一致，理由见 <see cref="WebPDecoder"/>）：
/// 带 Orientation 的文件照样解出存储方向的像素，Identify 报存储尺寸。
/// </summary>
public class WebPOrientationTests
{
    private const int StoredWidth = 200;
    private const int StoredHeight = 100;

    private static readonly Rgba32 Red = new(255, 0, 0);
    private static readonly Rgba32 Blue = new(0, 0, 255);

    [Theory]
    [InlineData(6, true, true)]
    [InlineData(6, false, true)]
    [InlineData(8, true, false)]
    [InlineData(5, true, true)]
    [InlineData(3, false, false)]
    public void ExifOrientation_IsIgnored_EvenWithAutoOrient(int orientation, bool littleEndian, bool withPrefix)
    {
        var data = FileWithOrientation(orientation, littleEndian, withPrefix);
        var options = new ImageDecodeOptions { AutoOrient = true };

        // 先确认样本里的 EXIF 块确实带着这个方向（否则这个测试会因为 EXIF 写坏而假绿）
        var exifAt = data.AsSpan(12).IndexOf("EXIF"u8) + 12;
        var exifLength = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(exifAt + 4));
        ExifOrientationReader.Read(data.AsSpan(exifAt + 8, exifLength)).ShouldBe(orientation);

        var info = WebPDecoder.Instance.Identify(data, options);
        var image = WebPDecoder.Instance.Decode(data, options, CancellationToken.None);

        (info.Width, info.Height).ShouldBe((StoredWidth, StoredHeight));
        (image.Width, image.Height).ShouldBe((StoredWidth, StoredHeight));
        image[0, 0].ShouldBe(Red);
        image[99, 99].ShouldBe(Red);
        image[100, 0].ShouldBe(Blue);
        image[199, 99].ShouldBe(Blue);
    }

    [Fact]
    public void ExifOrientation_GivesTheSameResultWithAndWithoutAutoOrient()
    {
        var data = FileWithOrientation(6, littleEndian: false, withPrefix: false);

        var oriented = WebPDecoder.Instance.Decode(data, new ImageDecodeOptions { AutoOrient = true }, CancellationToken.None);
        var stored = WebPDecoder.Instance.Decode(data, new ImageDecodeOptions { AutoOrient = false }, CancellationToken.None);

        oriented.GetPixelSpan().SequenceEqual(stored.GetPixelSpan()).ShouldBeTrue();
    }

    [Fact]
    public void ThroughTheFacade_IdentifyAndDecodeAgreeOnTheStoredSize()
    {
        var data = FileWithOrientation(6, littleEndian: true, withPrefix: false);

        var info = ImageCodec.Identify(data);
        var image = ImageCodec.Decode(data);

        (info.Width, info.Height).ShouldBe((image.Width, image.Height));
        (image.Width, image.Height).ShouldBe((StoredWidth, StoredHeight));
    }

    /// <summary>
    /// 200x100 的无损图（左半红、右半蓝），VP8X + VP8L + EXIF，EXIF 里只有一个 Orientation 条目
    /// （与 Pillow 用 <c>exif=</c> 存出的文件同一种结构）。
    /// </summary>
    private static byte[] FileWithOrientation(int orientation, bool littleEndian, bool withPrefix)
    {
        var image = new RasterImage(StoredWidth, StoredHeight, Blue);
        for (var y = 0; y < StoredHeight; y++)
        {
            image.GetRowSpan(y)[..100].Fill(Red);
        }

        var lossless = WebPEncoder.EncodeLossless(image);
        var vp8L = lossless.AsSpan(20, BinaryPrimitives.ReadInt32LittleEndian(lossless.AsSpan(16))).ToArray();

        var tiff = new byte[26];
        if (littleEndian)
        {
            "II"u8.CopyTo(tiff);
            BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(2), 42);
            BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(4), 8);
            BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(8), 1);
            BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(10), 0x0112);
            BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(12), 3);
            BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(14), 1);
            BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(18), (ushort)orientation);
        }
        else
        {
            "MM"u8.CopyTo(tiff);
            BinaryPrimitives.WriteUInt16BigEndian(tiff.AsSpan(2), 42);
            BinaryPrimitives.WriteUInt32BigEndian(tiff.AsSpan(4), 8);
            BinaryPrimitives.WriteUInt16BigEndian(tiff.AsSpan(8), 1);
            BinaryPrimitives.WriteUInt16BigEndian(tiff.AsSpan(10), 0x0112);
            BinaryPrimitives.WriteUInt16BigEndian(tiff.AsSpan(12), 3);
            BinaryPrimitives.WriteUInt32BigEndian(tiff.AsSpan(14), 1);
            BinaryPrimitives.WriteUInt16BigEndian(tiff.AsSpan(18), (ushort)orientation);
        }

        byte[] exif = withPrefix ? [.. "Exif\0\0"u8, .. tiff] : tiff;
        return Vp8LStreamBuilder.Riff(
            Vp8LStreamBuilder.Vp8X(StoredWidth, StoredHeight, 0x08),
            Vp8LStreamBuilder.Chunk("VP8L", vp8L),
            Vp8LStreamBuilder.Chunk("EXIF", exif));
    }
}
