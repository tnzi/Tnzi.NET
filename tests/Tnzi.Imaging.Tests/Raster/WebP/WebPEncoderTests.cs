using System.Buffers.Binary;
using Tnzi.Imaging.Raster.Codecs.WebP;
using Xunit.Sdk;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 无损编码器：编出的文件经本包解码器逐像素还原（包括透明像素下的 RGB），文件结构合法。
/// </summary>
/// <remarks>
/// 开发时另用 libwebp（ImageMagick 与 Pillow）解码过同一批输出，结果与输入逐字节相同；CI 上没有这些工具，
/// 这里只做自身往返。
/// </remarks>
public class WebPEncoderTests
{
    public static TheoryData<string> Sources => new(WebPLosslessConformanceTests.FixtureNames);

    [Theory]
    [MemberData(nameof(Sources))]
    public void RoundTrip_FixtureImages(string name)
    {
        var source = WebPDecoder.Instance.Decode(WebPAssets.Read($"{name}.webp"), ImageDecodeOptions.Default, CancellationToken.None);
        AssertRoundTrip(source);
    }

    [Fact]
    public void RoundTrip_TransparentImage_KeepsRgbUnderZeroAlpha()
    {
        var image = new RasterImage(33, 17);
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                image[x, y] = new Rgba32((byte)(x * 7), (byte)(y * 13), (byte)(x ^ y), (byte)(x % 3 == 0 ? 0 : x * 8));
            }
        }

        var encoded = AssertRoundTrip(image);
        AlphaIsUsedBit(encoded).ShouldBeTrue();
    }

    [Fact]
    public void RoundTrip_OpaqueImage_ClearsAlphaIsUsed()
    {
        var image = new RasterImage(20, 10, new Rgba32(1, 2, 3));
        image[5, 5] = new Rgba32(200, 100, 50);

        var encoded = AssertRoundTrip(image);
        AlphaIsUsedBit(encoded).ShouldBeFalse();
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 40)]
    [InlineData(57, 1)]
    [InlineData(2, 2)]
    [InlineData(300, 7)]
    public void RoundTrip_SmallAndThinImages(int width, int height)
    {
        var random = new Random(width * 1000 + height);
        var image = new RasterImage(width, height);
        foreach (ref var pixel in image.GetPixelSpan())
        {
            pixel = new Rgba32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
        }

        AssertRoundTrip(image);
    }

    [Fact]
    public void RoundTrip_NoiseRunsAndFlatAreas()
    {
        // 随机噪声（几乎无可预测性）、长串同色（4096 上限的复制）与周期图样（远距离复制）拼在一起
        var random = new Random(42);
        var image = new RasterImage(160, 120);
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                image[x, y] = y switch
                {
                    < 40 => new Rgba32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256)),
                    < 80 => new Rgba32(10, 20, 30, 255),
                    _ => new Rgba32((byte)(x % 5 * 40), (byte)(y % 3 * 60), 7, 255),
                };
            }
        }

        AssertRoundTrip(image);
    }

    [Theory]
    [InlineData(2, 3)]
    [InlineData(4, 2)]
    [InlineData(13, 1)]
    [InlineData(17, 0)]
    public void FewColors_AreEncodedWithColorIndexing(int colors, int expectedPackingBits)
    {
        var image = new RasterImage(61, 29);
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var c = ((x / 4) + (y / 3 * 5)) % colors;
                image[x, y] = new Rgba32((byte)(c * 37), (byte)c, (byte)(255 - c), (byte)(c % 2 == 0 ? 255 : 100));
            }
        }

        var encoded = AssertRoundTrip(image);

        var features = new Vp8LFeatures();
        Vp8LDecoder.Decode(WebPContainer.Parse(encoded).Frame.Bitstream.Slice(encoded), ImageDecodeOptions.Default, CancellationToken.None, features);
        features.Transforms.ShouldBe([Vp8LTransformType.ColorIndexing]);
        features.ColorTableSize.ShouldBe(colors);
        Vp8LInverseTransforms.PackingBits(features.ColorTableSize).ShouldBe(expectedPackingBits);
    }

    [Fact]
    public void ManyColors_AreEncodedWithSubtractGreenAndPredictor()
    {
        var random = new Random(7);
        var image = new RasterImage(64, 64);
        foreach (ref var pixel in image.GetPixelSpan())
        {
            pixel = new Rgba32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
        }

        var encoded = AssertRoundTrip(image);

        var features = new Vp8LFeatures();
        Vp8LDecoder.Decode(WebPContainer.Parse(encoded).Frame.Bitstream.Slice(encoded), ImageDecodeOptions.Default, CancellationToken.None, features);
        features.Transforms.ShouldBe([Vp8LTransformType.SubtractGreen, Vp8LTransformType.Predictor]);
    }

    [Fact]
    public void BackwardReferences_NeverRunPastTheImageEnd_OrBeforeItsStart()
    {
        // 长串同色一直延伸到最后一个像素，周期图样，以及宽 1 的图：最容易让匹配越过末尾的形状
        var random = new Random(3);
        var images = new[]
        {
            Enumerable.Repeat(0xFF102030u, 10_000).ToArray(),
            Enumerable.Range(0, 9_999).Select(i => (uint)(i % 7)).ToArray(),
            Enumerable.Range(0, 5_000).Select(i => i < 4_000 ? (uint)random.Next() : 0u).ToArray(),
        };

        foreach (var argb in images)
        {
            foreach (var width in new[] { 1, 13, 100 })
            {
                var position = 0;
                foreach (var token in Vp8LBackwardReferences.Find(argb, width))
                {
                    if (token.IsCopy)
                    {
                        token.Length.ShouldBeLessThanOrEqualTo(argb.Length - position);
                        Vp8LDistanceMap.ToDistance(token.DistanceCode, width).ShouldBeLessThanOrEqualTo(position);
                        position += token.Length;
                    }
                    else
                    {
                        position++;
                    }
                }

                position.ShouldBe(argb.Length);
            }
        }
    }

    [Fact]
    public void Encode_RejectsImagesWiderThanTheFormatAllows()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => WebPEncoder.EncodeLossless(new RasterImage(16385, 1)));
    }

    [Fact]
    public void Encode_WritesASimpleLosslessFile()
    {
        var encoded = WebPEncoder.EncodeLossless(new RasterImage(3, 2, Rgba32.White));

        encoded.AsSpan(0, 4).SequenceEqual("RIFF"u8).ShouldBeTrue();
        BinaryPrimitives.ReadUInt32LittleEndian(encoded.AsSpan(4)).ShouldBe((uint)(encoded.Length - 8));
        encoded.AsSpan(8, 8).SequenceEqual("WEBPVP8L"u8).ShouldBeTrue();
        (encoded.Length % 2).ShouldBe(0);

        var info = WebPDecoder.Instance.Identify(encoded, ImageDecodeOptions.Default);
        (info.Width, info.Height).ShouldBe((3, 2));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(4096)]
    [InlineData(786433)]
    [InlineData(1048576)]
    public void PrefixedValues_EncodeToWhatTheDecoderReadsBack(int value)
    {
        var (prefix, extraBits, extra) = Vp8LEncoder.EncodePrefixedValue(value);

        if (prefix < 4)
        {
            (prefix + 1).ShouldBe(value);
            return;
        }

        ((prefix - 2) >> 1).ShouldBe(extraBits);
        (((2 + (prefix & 1)) << extraBits) + extra + 1).ShouldBe(value);
    }

    [Fact]
    public void DistanceCodes_MapBackToTheSameDistance()
    {
        foreach (var width in new[] { 1, 2, 7, 8, 9, 16, 100 })
        {
            for (var distance = 1; distance < (width * 9) + 20; distance++)
            {
                Vp8LDistanceMap.ToDistance(Vp8LDistanceMap.ToCode(distance, width), width).ShouldBe(distance, $"width {width}");
            }
        }
    }

    private static byte[] AssertRoundTrip(RasterImage image)
    {
        var encoded = WebPEncoder.EncodeLossless(image);
        var decoded = WebPDecoder.Instance.Decode(encoded, ImageDecodeOptions.Default, CancellationToken.None);

        decoded.Width.ShouldBe(image.Width);
        decoded.Height.ShouldBe(image.Height);
        var expected = image.GetPixelSpan();
        var actual = decoded.GetPixelSpan();
        for (var i = 0; i < expected.Length; i++)
        {
            if (expected[i] != actual[i])
            {
                throw new XunitException($"Pixel ({i % image.Width}, {i / image.Width}) round-tripped to {actual[i]} instead of {expected[i]}.");
            }
        }

        return encoded;
    }

    /// <summary>VP8L 头第 29 位（从 0 计，位于第 5 个字节之后的第 28 位）：alpha_is_used。</summary>
    private static bool AlphaIsUsedBit(byte[] file) => ((BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(21)) >> 28) & 1) == 1;
}
