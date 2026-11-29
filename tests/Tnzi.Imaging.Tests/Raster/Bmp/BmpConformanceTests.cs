using Tnzi.Imaging.Raster.Codecs.Bmp;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// BMP 各变体与参考结果逐字节相等：每种位深、每种压缩、每种信息头长度、自上而下、掩码的各种宽度。
/// </summary>
/// <remarks>
/// 样本与参考的来历见 <c>Assets/generate.py</c>：Pillow / ImageMagick 写出的文件以 Pillow 的解码为参考，
/// 两者都写不出的变体按字节拼出，以拼它所用的 RGBA 图为参考（脚本运行时同时打印 Pillow 与 ImageMagick 的解码是否一致）。
/// </remarks>
public class BmpConformanceTests
{
    public static TheoryData<string, int, int> Fixtures()
    {
        var data = new TheoryData<string, int, int>();
        foreach (var line in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Raster", "Bmp", "Assets", "fixtures.txt")).Where(l => l.Length > 0))
        {
            var parts = line.Split(' ');
            data.Add(parts[0], int.Parse(parts[1]), int.Parse(parts[2]));
        }

        return data;
    }

    [Fact]
    public void Fixtures_CoverEveryBitCountCompressionAndHeaderSize()
    {
        var names = Fixtures().Select(row => (string)row[0]).ToList();

        names.Count.ShouldBe(30);
        foreach (var variant in new[] { "mono1", "core1", "pal4", "core4", "pal8", "core8", "555", "565", "444", "1555", "rgb24", "core24", "rgb32", "argb8888", "1010102", "noalpha", "alpha-all-zero", "rgb32-alpha", "alphabitfields", "rle8", "rle4", "delta", "topdown", "v2-", "v3-", "v4-", "v5-", "short-palette" })
        {
            names.ShouldContain(n => n.Contains(variant), $"No fixture covers {variant}.");
        }
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Fixture_DecodesToTheReferencePixels(string name, int width, int height)
    {
        var file = RasterAssert.ReadAsset($"Raster/Bmp/Assets/{name}.bmp");

        var info = BmpDecoder.Instance.Identify(file, ImageDecodeOptions.Default);
        var image = BmpDecoder.Instance.Decode(file, ImageDecodeOptions.Default, CancellationToken.None);

        (info.Width, info.Height).ShouldBe((width, height));
        info.Format.ShouldBe(new ImageFormatInfo("BMP", "image/bmp", ".bmp"));
        RasterAssert.EqualsReference(image, RasterAssert.ReadAsset($"Raster/Bmp/Assets/{name}.rgba"), width, height);
    }

    [Fact]
    public void Facade_DetectsAndDecodesBmp()
    {
        var file = RasterAssert.ReadAsset("Raster/Bmp/Assets/pillow-rgb24.bmp");

        ImageCodec.DetectFormat(file)!.FormatName.ShouldBe("BMP");
        ImageCodec.Decode(file).Width.ShouldBe(13);
    }
}
