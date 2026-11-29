using Tnzi.Imaging.Raster.Codecs.Png;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// PngSuite（Willem van Schaik 的官方 PNG 测试集）逐张对照 libpng 的解码结果。
/// </summary>
/// <remarks>
/// <para>
/// 合法的 161 张覆盖全部颜色类型与位深、隔行与不隔行、各种尺寸（1×1 到 40×40，Adam7 的空遍）、
/// 五种滤波、多个 IDAT、zlib 各压缩级别、tRNS、以及解码器应当忽略的辅助块（gAMA、cHRM、iCCP、文本、时间、exif……）。
/// 每张都与 libpng（经 ImageMagick）解出的 RGBA 逐字节相等：基础与透明度系列对比原始字节（失败时报出像素位置），
/// 其余按 RGBA 字节的 SHA-256 比对。生成方式见 <c>Assets/generate.sh</c>。
/// </para>
/// <para>
/// x*.png 是测试集里的损坏文件，必须全部被拒绝。
/// </para>
/// </remarks>
public class PngSuiteConformanceTests
{
    private const string SuiteDirectory = "Raster/Png/Assets/suite";

    public static TheoryData<string, int, int, string> ValidImages()
    {
        var data = new TheoryData<string, int, int, string>();
        var manifest = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Raster", "Png", "Assets", "reference-sha256.txt"));
        foreach (var line in manifest.Where(l => l.Length > 0))
        {
            var parts = line.Split(' ');
            data.Add(parts[0], int.Parse(parts[1]), int.Parse(parts[2]), parts[3]);
        }

        return data;
    }

    public static TheoryData<string> ImagesWithRawReference() =>
    [
        .. Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Raster", "Png", "Assets", "suite"), "*.rgba")
            .Select(Path.GetFileNameWithoutExtension)
            .OrderBy(n => n, StringComparer.Ordinal)
            .Select(n => n!)
    ];

    [Fact]
    public void Manifest_CoversTheWholeValidSuite()
    {
        ValidImages().Count.ShouldBe(161);
        ImagesWithRawReference().Count.ShouldBeGreaterThanOrEqualTo(44);
    }

    [Theory]
    [MemberData(nameof(ValidImages))]
    public void ValidImage_DecodesToTheSamePixelsAsLibpng(string name, int width, int height, string sha256)
    {
        var image = PngDecoder.Instance.Decode(RasterAssert.ReadAsset($"{SuiteDirectory}/{name}.png"), ImageDecodeOptions.Default, CancellationToken.None);

        image.Width.ShouldBe(width);
        image.Height.ShouldBe(height);
        PngTestFiles.Sha256(image).ShouldBe(sha256, $"{name} decodes to different pixels than libpng.");
    }

    [Theory]
    [MemberData(nameof(ImagesWithRawReference))]
    public void BasicAndTransparencyImages_MatchLibpngPixelForPixel(string name)
    {
        var file = RasterAssert.ReadAsset($"{SuiteDirectory}/{name}.png");
        var info = PngDecoder.Instance.Identify(file, ImageDecodeOptions.Default);
        var image = PngDecoder.Instance.Decode(file, ImageDecodeOptions.Default, CancellationToken.None);

        RasterAssert.EqualsReference(image, RasterAssert.ReadAsset($"{SuiteDirectory}/{name}.rgba"), info.Width, info.Height);
    }

    [Theory]
    [MemberData(nameof(ValidImages))]
    public void Identify_ReportsTheSize(string name, int width, int height, string sha256)
    {
        _ = sha256;
        var info = PngDecoder.Instance.Identify(RasterAssert.ReadAsset($"{SuiteDirectory}/{name}.png"), ImageDecodeOptions.Default);

        info.Format.FormatName.ShouldBe("PNG");
        info.Format.MimeType.ShouldBe("image/png");
        info.Format.FileExtension.ShouldBe(".png");
        (info.Width, info.Height).ShouldBe((width, height));
    }

    [Theory]
    [InlineData("xs1n0g01")] // 签名第 1 字节最高位被清掉
    [InlineData("xs2n0g01")] // 签名第 2 字节是 'Q'
    [InlineData("xs4n0g01")] // 签名第 4 字节是小写
    [InlineData("xs7n0g01")] // 签名第 7 字节是空格而不是 Ctrl-Z
    [InlineData("xcrn0g04")] // 被文本传输加了 CR
    [InlineData("xlfn0g04")] // 被文本传输加了 LF
    public void BrokenSignature_IsNotRecognisedAsPng(string name)
    {
        var file = RasterAssert.ReadAsset($"{SuiteDirectory}/{name}.png");

        PngDecoder.Instance.IsMatch(file).ShouldBeFalse();
        Should.Throw<UnknownImageFormatException>(() => PngDecoder.Instance.Decode(file, ImageDecodeOptions.Default, CancellationToken.None));
        Should.Throw<UnknownImageFormatException>(() => PngDecoder.Instance.Identify(file, ImageDecodeOptions.Default));
    }

    [Theory]
    [InlineData("xc1n0g08")] // 颜色类型 1
    [InlineData("xc9n2c08")] // 颜色类型 9
    [InlineData("xd0n2c08")] // 位深 0
    [InlineData("xd3n2c08")] // 位深 3
    [InlineData("xd9n2c08")] // 位深 99
    [InlineData("xhdn0g08")] // IHDR 的 CRC 不对
    [InlineData("xcsn0g01")] // IDAT 的 CRC 不对
    [InlineData("xdtn0g01")] // 没有 IDAT
    public void BrokenContent_IsRejectedAsCorrupt(string name)
    {
        var file = RasterAssert.ReadAsset($"{SuiteDirectory}/{name}.png");

        PngDecoder.Instance.IsMatch(file).ShouldBeTrue();
        Should.Throw<InvalidImageContentException>(() => PngDecoder.Instance.Decode(file, ImageDecodeOptions.Default, CancellationToken.None));
    }

    [Fact]
    public void EveryBrokenFileInTheSuite_IsCovered()
    {
        var broken = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Raster", "Png", "Assets", "suite"), "x*.png");

        broken.Length.ShouldBe(14);
        foreach (var path in broken)
        {
            var file = File.ReadAllBytes(path);
            Should.Throw<ImageFormatException>(() => PngDecoder.Instance.Decode(file, ImageDecodeOptions.Default, CancellationToken.None), Path.GetFileName(path));
        }
    }

    [Fact]
    public void Facade_DetectsAndDecodesPng()
    {
        var file = RasterAssert.ReadAsset($"{SuiteDirectory}/basn6a08.png");

        ImageCodec.DetectFormat(file)!.FormatName.ShouldBe("PNG");
        ImageCodec.Decode(file).Width.ShouldBe(32);
    }
}
