using System.Buffers.Binary;
using Tnzi.Imaging.Raster.Codecs.Png;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// PNG 解码器的变异模糊测试：每种颜色类型与隔行方式各一份样本，合计 7,500 次随机变异加逐位置截断；
/// 另有 6,000 次「变异后把 CRC 修好」的变异，让损坏越过 CRC 校验、打到 IHDR 字段、eXIf、zlib 流与滤波字节上；
/// APNG 第一帧的路径另跑 1,500 次普通变异与 1,000 次修好 CRC 的变异。
/// </summary>
public class PngDecoderFuzzTests
{
    [Theory]
    [InlineData("basn6a08", 1)] // RGBA 8 位
    [InlineData("basi3p02", 2)] // 2 位索引、Adam7
    [InlineData("tbrn2c08", 3)] // RGB + tRNS
    [InlineData("basi0g16", 4)] // 16 位灰度、Adam7
    [InlineData("oi9n2c16", 5)] // 16 位 RGB，每个 IDAT 一个字节
    public void MutatedFiles_FailOnlyWithFormatOrLimitExceptions(string name, int seed)
    {
        var sample = RasterAssert.ReadAsset($"Raster/Png/Assets/suite/{name}.png");

        DecoderFuzz.Run(PngDecoder.Instance, sample, iterations: 1_500, seed);
    }

    [Theory]
    [InlineData("basn2c08", 11)]
    [InlineData("basi6a16", 12)]
    [InlineData("tbbn3p08", 13)]
    [InlineData("s35i3p04", 14)]
    [InlineData("basn0g01", 15)]
    [InlineData("exif2c08", 17)] // eXIf（方向 1，大端 TIFF）：变异打到方向读取上
    public void MutatedFilesWithRepairedCrcs_FailOnlyWithFormatOrLimitExceptions(string name, int seed)
    {
        var sample = RasterAssert.ReadAsset($"Raster/Png/Assets/suite/{name}.png");
        var options = new ImageDecodeOptions { MaxPixels = 4_000_000 };
        var random = new Random(seed);

        for (var i = 0; i < 1_000; i++)
        {
            var mutated = (byte[])sample.Clone();
            for (var n = random.Next(1, 4); n > 0; n--)
            {
                mutated[random.Next(8, mutated.Length)] ^= (byte)random.Next(1, 256);
            }

            RepairCrcs(mutated);
            DecoderFuzz.Survive(PngDecoder.Instance, mutated, options, TimeSpan.FromSeconds(15), $"CRC-repaired iteration {i} (seed {seed})");
        }
    }

    [Fact]
    public void MutatedAnimatedFiles_FailOnlyWithFormatOrLimitExceptions()
    {
        // 第一个动画帧的路径（fcTL 的位置与尺寸、fdAT 的序号与拼接）：普通变异，加上修好 CRC 的变异
        var sample = PngAnimationTests.HiddenDefaultSample();
        var options = new ImageDecodeOptions { MaxPixels = 4_000_000 };
        var random = new Random(16);

        DecoderFuzz.Run(PngDecoder.Instance, sample, iterations: 1_500, seed: 6);
        for (var i = 0; i < 1_000; i++)
        {
            var mutated = (byte[])sample.Clone();
            for (var n = random.Next(1, 4); n > 0; n--)
            {
                mutated[random.Next(8, mutated.Length)] ^= (byte)random.Next(1, 256);
            }

            RepairCrcs(mutated);
            DecoderFuzz.Survive(PngDecoder.Instance, mutated, options, TimeSpan.FromSeconds(15), $"CRC-repaired APNG iteration {i}");
        }
    }

    /// <summary>重算每个结构仍然完整的块的 CRC。</summary>
    private static void RepairCrcs(byte[] file)
    {
        for (var at = 8; at + 12 <= file.Length;)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(at));
            if (length > (uint)(file.Length - at - 12))
            {
                return;
            }

            var crc = Crc32.Compute(file.AsSpan(at + 4, 4), file.AsSpan(at + 8, (int)length));
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(at + 8 + (int)length), crc);
            at += 12 + (int)length;
        }
    }
}
