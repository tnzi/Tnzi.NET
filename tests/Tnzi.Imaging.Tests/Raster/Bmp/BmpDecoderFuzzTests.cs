using Tnzi.Imaging.Raster.Codecs.Bmp;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// BMP 解码器的变异模糊测试：索引、RLE8 / RLE4、掩码与 core 头各一份样本，合计 7,500 次随机变异加逐位置截断。
/// </summary>
public class BmpDecoderFuzzTests
{
    [Theory]
    [InlineData("pillow-pal8", 21)]
    [InlineData("crafted-rle8", 22)]
    [InlineData("crafted-rle4", 23)]
    [InlineData("crafted-v5-bitfields32-1010102", 24)]
    [InlineData("magick-core4", 25)]
    public void MutatedFiles_FailOnlyWithFormatOrLimitExceptions(string name, int seed)
    {
        var sample = RasterAssert.ReadAsset($"Raster/Bmp/Assets/{name}.bmp");

        DecoderFuzz.Run(BmpDecoder.Instance, sample, iterations: 1_500, seed);
    }
}
