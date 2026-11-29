using Tnzi.Imaging.Raster.Codecs.Tiff;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// TIFF 解码与参考解码器 libtiff 的 RGBA 输出逐字节一致。
/// </summary>
/// <remarks>
/// <para>
/// 样本由 <c>Assets/generate.sh</c> 用 libtiff 写出（ImageMagick 与 Pillow 两条路径），覆盖各种压缩方式、
/// 位深、颜色模型、alpha、分平面、分块、条带行数、位序、字节序、方向与多页传真；
/// <c>Assets/manifest.txt</c> 记着每个样本对应的参考 RGBA、尺寸与允许误差。
/// </para>
/// <para>
/// 参考输出是 libtiff 自己的 <c>TIFFReadRGBAImageOriented</c>。两类例外改用 ImageMagick（同样经 libtiff 解压）的输出：
/// 带 alpha 的样本（libtiff 的 RGBA 接口输出预乘像素，而本解码器输出非预乘），以及方向样本（libtiff 不做转置）。
/// 预乘 alpha 的还原 ImageMagick 截断、本解码器四舍五入，这三个样本允许 1 的误差，其余全部逐字节相等。
/// </para>
/// </remarks>
public class TiffConformanceTests
{
    private const string AssetDirectory = "Raster/Tiff/Assets";

    /// <summary>允许误差的样本（预乘 alpha 的还原取整不同）至少要有的 PSNR。</summary>
    private const double MinAlphaPsnr = 50;

    /// <summary>manifest 里的每一行：样本、参考输出、宽、高、是否按方向标记转正、允许的最大通道误差。</summary>
    public static TheoryData<string, string, int, int, bool, int> Fixtures()
    {
        var data = new TheoryData<string, string, int, int, bool, int>();
        var manifest = Path.Combine(AppContext.BaseDirectory, "Raster", "Tiff", "Assets", "manifest.txt");
        foreach (var line in File.ReadAllLines(manifest))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 6)
            {
                data.Add(parts[0], parts[1], int.Parse(parts[2]), int.Parse(parts[3]), parts[4] == "1", int.Parse(parts[5]));
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Decode_MatchesLibtiff(string fixture, string reference, int width, int height, bool autoOrient, int tolerance)
    {
        var data = RasterAssert.ReadAsset($"{AssetDirectory}/{fixture}");
        var expected = RasterAssert.ReadAsset($"{AssetDirectory}/{reference}");

        var image = TiffDecoder.Instance.Decode(data, new ImageDecodeOptions { AutoOrient = autoOrient }, CancellationToken.None);

        if (tolerance == 0)
        {
            RasterAssert.EqualsReference(image, expected, width, height);
        }
        else
        {
            RasterAssert.CloseToReference(image, expected, width, height, tolerance, MinAlphaPsnr);
        }
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Identify_ReportsTheDecodedSize(string fixture, string reference, int width, int height, bool autoOrient, int tolerance)
    {
        _ = reference;
        _ = tolerance;
        var data = RasterAssert.ReadAsset($"{AssetDirectory}/{fixture}");

        var info = TiffDecoder.Instance.Identify(data, new ImageDecodeOptions { AutoOrient = autoOrient });

        info.Format.FormatName.ShouldBe("TIFF");
        info.Width.ShouldBe(width);
        info.Height.ShouldBe(height);
    }

    [Fact]
    public void Identify_WithoutAutoOrient_ReportsTheStoredSize()
    {
        var data = RasterAssert.ReadAsset($"{AssetDirectory}/rgb8-orient6.tif");

        var info = TiffDecoder.Instance.Identify(data, new ImageDecodeOptions { AutoOrient = false });
        var image = TiffDecoder.Instance.Decode(data, new ImageDecodeOptions { AutoOrient = false }, CancellationToken.None);

        info.Width.ShouldBe(70);
        info.Height.ShouldBe(46);
        image.Width.ShouldBe(70);
        image.Height.ShouldBe(46);
    }

    [Fact]
    public void Facade_DetectsAndDecodesTiff()
    {
        var data = RasterAssert.ReadAsset($"{AssetDirectory}/bilevel-g4.tif");

        ImageCodec.DetectFormat(data).ShouldBe(new ImageFormatInfo("TIFF", "image/tiff", ".tiff"));
        var image = ImageCodec.Decode(data);

        image.Width.ShouldBe(160);
        image.Height.ShouldBe(64);
    }
}
