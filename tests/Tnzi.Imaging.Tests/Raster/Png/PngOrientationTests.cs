using System.Buffers.Binary;
using Tnzi.Imaging.Raster.Codecs;
using Tnzi.Imaging.Raster.Codecs.Png;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// PNG 的 eXIf 方向：与 Chromium 一样，IDAT 之前的 eXIf 把像素转正，Identify 报告转正之后的宽高。
/// </summary>
/// <remarks>
/// 遮挡编辑按浏览器里显示的画面框选坐标；Chromium 对带 Orientation 的 PNG 转正显示，解码器不转的话，
/// 框选区域会落在未转正的像素上，被遮住的内容有一半还露在外面。
/// </remarks>
public class PngOrientationTests
{
    private const int Width = 3, Height = 2;

    /// <summary>3×2、每个像素各不相同的 RGB 图。</summary>
    private static readonly byte[] Scanlines = PngTestFiles.RgbScanlines(Width, Height, (x, y) => ((byte)(10 + x), (byte)(20 + y), 30));

    public static TheoryData<int, bool> OrientationsAndByteOrders()
    {
        var data = new TheoryData<int, bool>();
        for (var orientation = 1; orientation <= 8; orientation++)
        {
            data.Add(orientation, true);
            data.Add(orientation, false);
        }

        return data;
    }

    /// <summary>只有一个 Orientation 条目的 TIFF 结构（eXIf 块的内容，不带 "Exif\0\0" 前缀）。</summary>
    private static byte[] Exif(int orientation, bool littleEndian = true)
    {
        var tiff = new byte[8 + 2 + 12 + 4];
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

        return tiff;
    }

    private static byte[] Ihdr => PngTestFiles.Chunk("IHDR", PngTestFiles.Header(Width, Height));

    private static byte[] Idat => PngTestFiles.Chunk("IDAT", PngTestFiles.Zlib(Scanlines));

    private static byte[] Iend => PngTestFiles.Chunk("IEND", []);

    private static byte[] WithExifBeforeData(byte[] exif) => PngTestFiles.File(Ihdr, PngTestFiles.Chunk("eXIf", exif), Idat, Iend);

    private static RasterImage Decode(byte[] file, bool autoOrient = true) =>
        PngDecoder.Instance.Decode(file, new ImageDecodeOptions { AutoOrient = autoOrient }, CancellationToken.None);

    private static RasterImage Unrotated => Decode(PngTestFiles.File(Ihdr, Idat, Iend));

    [Theory]
    [MemberData(nameof(OrientationsAndByteOrders))]
    public void Orientation_IsAppliedToThePixels_AndIdentifyAgrees(int orientation, bool littleEndian)
    {
        var file = WithExifBeforeData(Exif(orientation, littleEndian));

        var image = Decode(file);
        var info = PngDecoder.Instance.Identify(file, ImageDecodeOptions.Default);

        (info.Width, info.Height).ShouldBe((image.Width, image.Height));
        (image.Width, image.Height).ShouldBe(OrientationTransform.SwapsDimensions(orientation) ? (Height, Width) : (Width, Height));
        PngTestFiles.ToRgba(image).ShouldBe(PngTestFiles.ToRgba(OrientationTransform.Apply(Unrotated, orientation, CancellationToken.None)));
    }

    [Fact]
    public void Orientation6_RotatesClockwise()
    {
        // 顺时针 90°：显示的左上角是存储的左下角
        var image = Decode(WithExifBeforeData(Exif(6)));

        image[0, 0].ShouldBe(Unrotated[0, Height - 1]);
        image[Height - 1, 0].ShouldBe(Unrotated[0, 0]);
        image[0, Width - 1].ShouldBe(Unrotated[Width - 1, Height - 1]);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(8)]
    public void AutoOrientOff_LeavesThePixelsAndTheReportedSizeAlone(int orientation)
    {
        var file = WithExifBeforeData(Exif(orientation));
        var options = new ImageDecodeOptions { AutoOrient = false };

        var info = PngDecoder.Instance.Identify(file, options);

        (info.Width, info.Height).ShouldBe((Width, Height));
        PngTestFiles.ToRgba(Decode(file, autoOrient: false)).ShouldBe(PngTestFiles.ToRgba(Unrotated));
    }

    [Fact]
    public void ExifAfterTheImageData_IsIgnored()
    {
        var file = PngTestFiles.File(Ihdr, Idat, PngTestFiles.Chunk("eXIf", Exif(6)), Iend);

        (Decode(file).Width, PngDecoder.Instance.Identify(file, ImageDecodeOptions.Default).Width).ShouldBe((Width, Width));
    }

    [Fact]
    public void OnlyTheFirstExifCounts()
    {
        var file = PngTestFiles.File(Ihdr, PngTestFiles.Chunk("eXIf", Exif(1)), PngTestFiles.Chunk("eXIf", Exif(6)), Idat, Iend);

        Decode(file).Width.ShouldBe(Width);
        PngDecoder.Instance.Identify(file, ImageDecodeOptions.Default).Width.ShouldBe(Width);
    }

    public static TheoryData<string, byte[]> CorruptExif() => new()
    {
        { "orientation 9", Exif(9) },
        { "orientation 0", Exif(0) },
        { "truncated IFD", Exif(6)[..12] },
        { "not TIFF", "hello, world"u8.ToArray() },
        { "empty", [] },
        { "IFD offset past the end", [.. "II"u8, 42, 0, 0xFF, 0xFF, 0, 0] },
        { "JPEG-style Exif prefix (Chromium does not rotate it)", [.. "Exif\0\0"u8, .. Exif(6)] },
    };

    [Theory]
    [MemberData(nameof(CorruptExif))]
    public void CorruptExif_FallsBackToNoRotation(string label, byte[] exif)
    {
        var file = WithExifBeforeData(exif);

        Decode(file).Width.ShouldBe(Width, label);
        PngDecoder.Instance.Identify(file, ImageDecodeOptions.Default).Width.ShouldBe(Width, label);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AStrayFdatBeforeTheImageData_DoesNotEndTheExifSearch(bool exifAfterFdat)
    {
        // Identify 与 Decode 曾各有一套停止规则：Identify 在 fdAT 处停、Decode 一直找到 IDAT，
        // eXIf 落在一个错位的 fdAT 之后时，Identify 报 3×2 而解出来是 2×3。现在两者共用一段代码，只在 IDAT 处停。
        var fdat = PngTestFiles.Chunk("fdAT", [0, 0, 0, 0, 0x7A, 0x7A]);
        var exif = PngTestFiles.Chunk("eXIf", Exif(6));
        var file = exifAfterFdat ? PngTestFiles.File(Ihdr, fdat, exif, Idat, Iend) : PngTestFiles.File(Ihdr, exif, fdat, Idat, Iend);

        var image = Decode(file);
        var info = PngDecoder.Instance.Identify(file, ImageDecodeOptions.Default);

        (image.Width, image.Height).ShouldBe((Height, Width));
        (info.Width, info.Height).ShouldBe((image.Width, image.Height));
    }

    [Fact]
    public void IdentifyAndDecode_AgreeOnAnExifAfterAStrayFdat()
    {
        // 审查时报告的原样文件：4×2 RGBA，IHDR、fdAT、eXIf（方向 6）、IDAT、IEND。
        var file = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAQAAAACCAYAAAB/qH1jAAAABmZkQVQAAAAAenppUcpgAAAAGmVYSWZNTQAqAAAACAABARIAAwAAAAEABgAAAAAAANZnS2kAAAASSURBVHicY/jPwPAfGTOgCwAADyEP8QQ3xp8AAAAASUVORK5CYII=");

        var image = Decode(file);
        var info = PngDecoder.Instance.Identify(file, ImageDecodeOptions.Default);

        (info.Width, info.Height).ShouldBe((image.Width, image.Height));
        (image.Width, image.Height).ShouldBe((2, 4));
    }

    [Fact]
    public void ExifWithACorruptCrc_FallsBackToNoRotation()
    {
        var exif = PngTestFiles.Chunk("eXIf", Exif(6));
        exif[^1] ^= 0x01;
        var file = PngTestFiles.File(Ihdr, exif, Idat, Iend);

        Decode(file).Width.ShouldBe(Width);
        PngDecoder.Instance.Identify(file, ImageDecodeOptions.Default).Width.ShouldBe(Width);
    }

    [Fact]
    public void AnimatedPngWithAHiddenDefaultImage_RotatesItsFirstFrame()
    {
        // 画布 4×5，第一帧 2×3 蓝色在 (1, 1)；方向 6 之后画布是 5×4
        var animated = PngAnimationTests.HiddenDefaultSample();
        var file = PngTestFiles.File([animated[8..33], PngTestFiles.Chunk("eXIf", Exif(6)), animated[33..]]);

        var image = Decode(file);
        var unrotated = Decode(file, autoOrient: false);

        (image.Width, image.Height).ShouldBe((5, 4));
        PngTestFiles.ToRgba(image).ShouldBe(PngTestFiles.ToRgba(OrientationTransform.Apply(unrotated, 6, CancellationToken.None)));
        unrotated[1, 1].ShouldBe(new Rgba32(0, 0, 255));
    }
}
