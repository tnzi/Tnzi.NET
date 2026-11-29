using Tnzi.Imaging.Raster.Codecs.Gif;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// GIF 解码器的变异模糊测试：全局表、局部表加隔行、透明扩展、动画、延迟清除各一份样本，合计 7,500 次随机变异加逐位置截断。
/// </summary>
public class GifDecoderFuzzTests
{
    [Theory]
    [InlineData("pillow-global-256", 31)]
    [InlineData("crafted-local-interlaced", 32)]
    [InlineData("crafted-transparent-gce", 33)]
    [InlineData("pillow-animated", 34)]
    [InlineData("crafted-deferred-clear", 35)]
    public void MutatedFiles_FailOnlyWithFormatOrLimitExceptions(string name, int seed)
    {
        var sample = RasterAssert.ReadAsset($"Raster/Gif/Assets/{name}.gif");

        DecoderFuzz.Run(GifDecoder.Instance, sample, iterations: 1_500, seed);
    }
}
