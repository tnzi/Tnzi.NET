using Tnzi.Imaging.Raster.Codecs.Gif;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// GIF 各变体与参考结果逐字节相等：全局 / 局部 / 无颜色表、透明、隔行、动画只取第一帧、各种 LZW 最小码长、
/// 码表写满后的延迟清除与满表清除、没有清除码与结束码的流、偏出屏幕的帧、零尺寸屏幕、GIF87a。
/// </summary>
/// <remarks>
/// 样本与参考的来历见 <c>Assets/generate.py</c>：Pillow / ImageMagick 写出的文件以 Pillow 解出的第一帧为参考；
/// 按字节拼出的文件以拼它所用的索引图（经颜色表）为参考，脚本运行时同时打印 Pillow 与 ImageMagick 的解码是否一致。
/// </remarks>
public class GifConformanceTests
{
    public static TheoryData<string, int, int> Fixtures()
    {
        var data = new TheoryData<string, int, int>();
        foreach (var line in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Raster", "Gif", "Assets", "fixtures.txt")).Where(l => l.Length > 0))
        {
            var parts = line.Split(' ');
            data.Add(parts[0], int.Parse(parts[1]), int.Parse(parts[2]));
        }

        return data;
    }

    [Fact]
    public void Fixtures_CoverTheRequiredVariants()
    {
        var names = Fixtures().Select(row => (string)row[0]).ToList();

        names.Count.ShouldBe(20);
        foreach (var variant in new[] { "global", "local", "no-color-table", "transparent", "interlaced", "animated", "mincode2", "mincode3", "mincode5", "mincode7", "deferred-clear", "clear-when-full", "no-clear-no-end", "frame-past-screen", "zero-screen", "gif87a", "index-past-table" })
        {
            names.ShouldContain(n => n.Contains(variant), $"No fixture covers {variant}.");
        }
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Fixture_DecodesToTheReferencePixels(string name, int width, int height)
    {
        var file = RasterAssert.ReadAsset($"Raster/Gif/Assets/{name}.gif");

        var info = GifDecoder.Instance.Identify(file, ImageDecodeOptions.Default);
        var image = GifDecoder.Instance.Decode(file, ImageDecodeOptions.Default, CancellationToken.None);

        (info.Width, info.Height).ShouldBe((width, height));
        info.Format.ShouldBe(new ImageFormatInfo("GIF", "image/gif", ".gif"));
        RasterAssert.EqualsReference(image, RasterAssert.ReadAsset($"Raster/Gif/Assets/{name}.rgba"), width, height);
    }

    [Fact]
    public void Facade_DetectsAndDecodesGif()
    {
        var file = RasterAssert.ReadAsset("Raster/Gif/Assets/pillow-animated.gif");

        ImageCodec.DetectFormat(file)!.FormatName.ShouldBe("GIF");
        ImageCodec.Decode(file).Width.ShouldBe(17);
    }
}
