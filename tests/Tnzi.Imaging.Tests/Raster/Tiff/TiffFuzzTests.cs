using Tnzi.Imaging.Raster.Codecs.Tiff;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// TIFF 解码器的变异模糊测试：每种压缩方式至少一个样本，外加分块、分平面、16 位、调色板、位序与字节序的组合。
/// </summary>
/// <remarks>
/// 共 12 个样本 × 900 次随机变异 = 10800 次，外加每个样本逐位置截断（<see cref="DecoderFuzz"/>）。
/// 种子固定，失败时断言信息里带着出问题的输入。
/// </remarks>
public class TiffFuzzTests
{
    private const int IterationsPerSample = 900;

    [Theory]
    [InlineData("rgb8-none-rows7.tif", 1)]
    [InlineData("rgb8-lzw-predictor.tif", 2)]
    [InlineData("rgb8-zip-predictor-tiled-planar.tif", 3)]
    [InlineData("rgb8-packbits-lsb-msb.tif", 4)]
    [InlineData("bilevel-mh.tif", 5)]
    [InlineData("bilevel-g3-2d.tif", 6)]
    [InlineData("bilevel-g3-tiled.tif", 7)]
    [InlineData("bilevel-g4-tiled.tif", 8)]
    [InlineData("bilevel-g4-rows16-msb.tif", 9)]
    [InlineData("palette4-none.tif", 10)]
    [InlineData("rgba16-lzw-predictor-associated-msb.tif", 11)]
    [InlineData("cmyk8-zip-planar.tif", 12)]
    public void MutatedSamples_FailOnlyWithFormatOrLimitExceptions(string fixture, int seed)
    {
        var sample = RasterAssert.ReadAsset($"Raster/Tiff/Assets/{fixture}");

        DecoderFuzz.Run(TiffDecoder.Instance, sample, IterationsPerSample, seed);
    }
}
