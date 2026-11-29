using Tnzi.Imaging.Raster.Codecs.Jpeg;
using Xunit.Abstractions;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// JPEG 解码结果与 libjpeg-turbo（经 Pillow）解出的 RGBA 比对。
/// </summary>
/// <remarks>
/// <para>
/// 样本与参考输出由 <c>Assets/generate.py</c> 生成：样本由 libjpeg-turbo 的 cjpeg / jpegtran / libjpeg API 写出，
/// 参考输出是 Pillow（同样基于 libjpeg-turbo）解出的 RGBA。两边用的是同一套算法（精确整数 IDCT、三角上采样、
/// JFIF 定点换算），所以容差只留给理论上不应出现的舍入差异；实际比对多数逐字节相等。
/// </para>
/// <para>
/// 非整数倍率的采样（<c>fractional.jpg</c>）libjpeg 解不了，参考是编码前的源图，容差按有损压缩放宽。
/// </para>
/// </remarks>
public class JpegDecoderConformanceTests
{
    private const string AssetDirectory = "Raster/Jpeg/Assets/";

    private readonly ITestOutputHelper _output;

    public JpegDecoderConformanceTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Theory]
    [InlineData("baseline-444", 61, 45)]
    [InlineData("baseline-422", 61, 45)]
    [InlineData("baseline-420", 61, 45)]
    [InlineData("baseline-440", 61, 45)]
    [InlineData("baseline-411", 61, 45)]
    [InlineData("baseline-32", 61, 45)]
    [InlineData("baseline-42", 61, 45)]
    [InlineData("baseline-mixed", 61, 45)]
    [InlineData("baseline-1x1", 1, 1)]
    [InlineData("baseline-17x9", 17, 9)]
    [InlineData("baseline-33x17-422", 33, 17)]
    [InlineData("gray", 61, 45)]
    [InlineData("gray-7x5", 7, 5)]
    [InlineData("restart-rows", 61, 45)]
    [InlineData("restart-mcus", 61, 45)]
    [InlineData("qtable16", 61, 45)]
    [InlineData("rgb-adobe", 61, 45)]
    [InlineData("rgb-ids", 61, 45)]
    [InlineData("cmyk", 61, 45)]
    [InlineData("ycck", 61, 45)]
    [InlineData("progressive-420", 61, 45)]
    [InlineData("progressive-gray", 61, 45)]
    [InlineData("progressive-restart", 61, 45)]
    [InlineData("progressive-spectral", 61, 45)]
    [InlineData("progressive-approx", 61, 45)]
    [InlineData("truncated", 61, 45)]
    [InlineData("truncated-progressive", 61, 45)]
    public void Decode_MatchesLibjpegTurbo(string name, int width, int height)
    {
        var image = Decode(name);

        var (maxError, psnr) = RasterAssert.CloseToReference(image, RasterAssert.ReadAsset($"{AssetDirectory}{name}.rgba"), width, height, maxChannelError: 2, minPsnr: 45);
        _output.WriteLine($"{name}: max channel error {maxError}, PSNR {psnr:F2} dB");
    }

    [Theory]
    [InlineData(1, 24, 16)]
    [InlineData(2, 24, 16)]
    [InlineData(3, 24, 16)]
    [InlineData(4, 24, 16)]
    [InlineData(5, 16, 24)]
    [InlineData(6, 16, 24)]
    [InlineData(7, 16, 24)]
    [InlineData(8, 16, 24)]
    public void Decode_AppliesExifOrientation(int orientation, int width, int height)
    {
        var name = $"orientation-{orientation}";
        var image = Decode(name);

        var (maxError, psnr) = RasterAssert.CloseToReference(image, RasterAssert.ReadAsset($"{AssetDirectory}{name}.rgba"), width, height, maxChannelError: 2, minPsnr: 45);
        _output.WriteLine($"{name}: max channel error {maxError}, PSNR {psnr:F2} dB");
    }

    [Theory]
    [InlineData(1, 24, 16)]
    [InlineData(4, 24, 16)]
    [InlineData(5, 16, 24)]
    [InlineData(8, 16, 24)]
    public void Identify_ReportsTheUprightSize(int orientation, int width, int height)
    {
        var info = JpegDecoder.Instance.Identify(RasterAssert.ReadAsset($"{AssetDirectory}orientation-{orientation}.jpg"), ImageDecodeOptions.Default);

        info.Width.ShouldBe(width);
        info.Height.ShouldBe(height);
        info.Format.MimeType.ShouldBe("image/jpeg");
    }

    [Fact]
    public void AutoOrientOff_KeepsTheStoredLayout()
    {
        var data = RasterAssert.ReadAsset($"{AssetDirectory}orientation-6.jpg");
        var options = new ImageDecodeOptions { AutoOrient = false };

        var image = JpegDecoder.Instance.Decode(data, options, CancellationToken.None);
        var info = JpegDecoder.Instance.Identify(data, options);

        image.Width.ShouldBe(24);
        image.Height.ShouldBe(16);
        info.Width.ShouldBe(24);
        info.Height.ShouldBe(16);
    }

    [Fact]
    public void Decode_NonIntegralSamplingRatios_IsCloseToTheSource()
    {
        var image = Decode("fractional");

        // 源图有尖锐的边缘与噪点，色度又按最近样本取，误差的上界取决于内容；PSNR 才是有意义的判据
        var (maxError, psnr) = RasterAssert.CloseToReference(image, RasterAssert.ReadAsset($"{AssetDirectory}fractional.source.rgba"), 61, 45, maxChannelError: 255, minPsnr: 21);
        _output.WriteLine($"fractional: max channel error {maxError}, PSNR {psnr:F2} dB against the source");
    }

    [Fact]
    public void Identify_ReadsTheFrameHeaderOnly()
    {
        var data = RasterAssert.ReadAsset($"{AssetDirectory}progressive-420.jpg");

        // 帧头之后全部截掉：识别不需要扫描数据
        var sos = IndexOfMarker(data, 0xDA);
        var info = JpegDecoder.Instance.Identify(data.AsSpan(0, sos), ImageDecodeOptions.Default);

        info.Width.ShouldBe(61);
        info.Height.ShouldBe(45);
    }

    [Fact]
    public void ImageCodec_FindsTheJpegDecoder()
    {
        var data = RasterAssert.ReadAsset($"{AssetDirectory}baseline-420.jpg");

        ImageCodec.DetectFormat(data)!.FormatName.ShouldBe("JPEG");
        ImageCodec.Decode(data).Width.ShouldBe(61);
    }

    private static RasterImage Decode(string name) =>
        JpegDecoder.Instance.Decode(RasterAssert.ReadAsset($"{AssetDirectory}{name}.jpg"), ImageDecodeOptions.Default, CancellationToken.None);

    private static int IndexOfMarker(byte[] data, byte marker)
    {
        for (var i = 2; i + 1 < data.Length; i++)
        {
            if (data[i] == 0xFF && data[i + 1] == marker)
            {
                return i;
            }
        }

        throw new InvalidOperationException($"Marker {marker:X2} not found.");
    }
}
