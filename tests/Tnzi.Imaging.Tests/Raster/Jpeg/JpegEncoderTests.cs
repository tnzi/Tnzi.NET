using Tnzi.Imaging.Raster.Codecs.Jpeg;
using Xunit.Abstractions;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// JPEG 编码器：经本包解码器往返，按质量检查失真；色度降采样的切换；透明度合成到白底；不完整 MCU 的补齐。
/// </summary>
/// <remarks>
/// <para>
/// 开发期间同一批输出（质量 1 / 50 / 75 / 90 / 100，67×43、17×9、1×1 与带透明度的 40×30）也交给
/// libjpeg-turbo（ImageMagick）与 Pillow 解过：两者都接受，彼此逐字节相同，与输入的 PSNR 也与本包解码器的结果一致；
/// 同样的输入交给 libjpeg-turbo 自己的编码器（同质量、同降采样），PSNR 相差不到 0.05 dB。CI 里没有这些工具，所以这里只做往返。
/// </para>
/// <para>
/// 往返的 PSNR 门槛按这张合成图实测值略低一点设定：图里有 1 像素宽的黑线与红色硬边圆，4:2:0 下色度边缘的失真占了大头。
/// </para>
/// </remarks>
public class JpegEncoderTests
{
    private readonly ITestOutputHelper _output;

    public JpegEncoderTests(ITestOutputHelper output)
    {
        _output = output;
    }

    /// <summary>
    /// 一张有平滑渐变、硬边色块与细线的合成图；<paramref name="transparent"/> 时左侧渐隐到全透明。
    /// </summary>
    internal static RasterImage Synthetic(int width, int height, bool transparent)
    {
        var image = new RasterImage(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var r = 30 + (200 * x / Math.Max(1, width - 1));
                var g = 50 + (180 * y / Math.Max(1, height - 1));
                var b = 220 - (150 * (x + y) / Math.Max(1, width + height - 2));
                if ((x - (width / 2)) * (x - (width / 2)) + (y - (height / 2)) * (y - (height / 2)) < width * height / 16)
                {
                    (r, g, b) = (230, 40, 60);
                }

                if (x == width / 3)
                {
                    (r, g, b) = (10, 10, 10);
                }

                var alpha = transparent ? Math.Clamp(255 * x / Math.Max(1, width / 2), 0, 255) : 255;
                image[x, y] = new Rgba32((byte)r, (byte)g, (byte)b, (byte)alpha);
            }
        }

        return image;
    }

    [Theory]
    [InlineData(1, 18)]
    [InlineData(50, 25)]
    [InlineData(75, 26.5)]
    [InlineData(90, 35.5)]
    [InlineData(100, 50)]
    public void Encode_RoundTrips_WithDistortionThatFallsAsQualityRises(int quality, double minPsnr)
    {
        var source = Synthetic(67, 43, transparent: false);

        var data = JpegEncoder.Encode(source, quality);
        var decoded = JpegDecoder.Instance.Decode(data, ImageDecodeOptions.Default, CancellationToken.None);

        var psnr = Psnr(source, decoded);
        _output.WriteLine($"quality {quality}: {data.Length} bytes, PSNR {psnr:F2} dB against the input");
        psnr.ShouldBeGreaterThanOrEqualTo(minPsnr);
    }

    [Theory]
    [InlineData(89, 0x22)]
    [InlineData(90, 0x11)]
    public void Encode_SubsamplesChromaBelowQuality90(int quality, int lumaSampling)
    {
        var data = JpegEncoder.Encode(Synthetic(20, 20, transparent: false), quality);

        var sof = IndexOfMarker(data, 0xC0);
        // SOF0：长度 2、精度 1、高 2、宽 2、分量数 1，然后第一个分量的 Ci、HV、Tq
        data[sof + 2 + 2 + 1 + 2 + 2 + 1 + 1].ShouldBe((byte)lumaSampling);
        data[sof + 2 + 2 + 1 + 2 + 2 + 1 + 4].ShouldBe((byte)0x11);
    }

    [Fact]
    public void Encode_WritesABaselineJfifFile()
    {
        var data = JpegEncoder.Encode(Synthetic(8, 8, transparent: false), 75);

        data.AsSpan(0, 4).ToArray().ShouldBe(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 });
        data.AsSpan(6, 5).ToArray().ShouldBe("JFIF\0"u8.ToArray());
        data.AsSpan(data.Length - 2).ToArray().ShouldBe(new byte[] { 0xFF, 0xD9 });
        IndexOfMarker(data, 0xC0).ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Encode_TransparentPixels_ComeOutWhite()
    {
        // 全透明的黑（新建 RasterImage 的默认值）：不合成的话会编码成黑色
        var data = JpegEncoder.Encode(new RasterImage(24, 16), 90);
        var decoded = JpegDecoder.Instance.Decode(data, ImageDecodeOptions.Default, CancellationToken.None);

        foreach (var pixel in decoded.GetPixelSpan())
        {
            pixel.R.ShouldBeGreaterThanOrEqualTo((byte)253);
            pixel.G.ShouldBeGreaterThanOrEqualTo((byte)253);
            pixel.B.ShouldBeGreaterThanOrEqualTo((byte)253);
            pixel.A.ShouldBe((byte)255);
        }
    }

    [Fact]
    public void Encode_HalfTransparentPixels_AreBlendedOntoWhite()
    {
        var image = new RasterImage(16, 16, new Rgba32(200, 0, 0, 128));

        var decoded = JpegDecoder.Instance.Decode(JpegEncoder.Encode(image, 100), ImageDecodeOptions.Default, CancellationToken.None);

        // 200 × 128/255 + 255 × 127/255 ≈ 227；0 × 128/255 + 255 × 127/255 ≈ 127
        var center = decoded[8, 8];
        ((int)center.R).ShouldBeInRange(224, 230);
        ((int)center.G).ShouldBeInRange(124, 130);
        ((int)center.B).ShouldBeInRange(124, 130);
    }

    [Fact]
    public void Encode_TransparentImage_MatchesTheSameImageCompositedByHand()
    {
        var transparent = Synthetic(40, 30, transparent: true);
        var composited = new RasterImage(40, 30);
        for (var y = 0; y < 30; y++)
        {
            for (var x = 0; x < 40; x++)
            {
                var p = transparent[x, y];
                composited[x, y] = new Rgba32(Blend(p.R, p.A), Blend(p.G, p.A), Blend(p.B, p.A));
            }
        }

        JpegEncoder.Encode(transparent, 75).ShouldBe(JpegEncoder.Encode(composited, 75));

        static byte Blend(byte channel, byte alpha) => (byte)(((channel * alpha) + (255 * (255 - alpha)) + 127) / 255);
    }

    [Theory]
    [InlineData(1, 1, 50)]
    [InlineData(1, 1, 95)]
    [InlineData(17, 9, 75)]
    [InlineData(33, 1, 75)]
    [InlineData(1, 33, 95)]
    [InlineData(31, 47, 60)]
    public void Encode_SizesThatAreNotMcuMultiples_DecodeToTheSameSize(int width, int height, int quality)
    {
        var source = Synthetic(width, height, transparent: false);

        var decoded = JpegDecoder.Instance.Decode(JpegEncoder.Encode(source, quality), ImageDecodeOptions.Default, CancellationToken.None);

        decoded.Width.ShouldBe(width);
        decoded.Height.ShouldBe(height);
        Psnr(source, decoded).ShouldBeGreaterThan(20);
    }

    [Fact]
    public void Encode_EdgeReplication_KeepsTheLastColumnFromDarkening()
    {
        // 一张 9×9 的纯白图：补齐区域若按 0 填充，最右一列与最下一行会被同一个块里的黑色拉暗
        var source = new RasterImage(9, 9, Rgba32.White);

        var decoded = JpegDecoder.Instance.Decode(JpegEncoder.Encode(source, 50), ImageDecodeOptions.Default, CancellationToken.None);

        decoded[8, 8].R.ShouldBeGreaterThanOrEqualTo((byte)250);
        decoded[8, 0].G.ShouldBeGreaterThanOrEqualTo((byte)250);
        decoded[0, 8].B.ShouldBeGreaterThanOrEqualTo((byte)250);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Encode_RejectsQualityOutsideOneToHundred(int quality)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => JpegEncoder.Encode(new RasterImage(4, 4), quality));
    }

    [Fact]
    public void Encode_RejectsNull()
    {
        Should.Throw<ArgumentNullException>(() => JpegEncoder.Encode(null!, 75));
    }

    private static double Psnr(RasterImage expected, RasterImage actual)
    {
        actual.Width.ShouldBe(expected.Width);
        actual.Height.ShouldBe(expected.Height);

        double squared = 0;
        var a = expected.GetPixelSpan();
        var b = actual.GetPixelSpan();
        for (var i = 0; i < a.Length; i++)
        {
            squared += Square(a[i].R - b[i].R) + Square(a[i].G - b[i].G) + Square(a[i].B - b[i].B);
        }

        var mse = squared / (a.Length * 3.0);
        return mse == 0 ? double.PositiveInfinity : 10 * Math.Log10(255.0 * 255.0 / mse);

        static double Square(int value) => (double)value * value;
    }

    private static int IndexOfMarker(byte[] data, byte marker)
    {
        for (var i = 2; i + 1 < data.Length; i++)
        {
            if (data[i] == 0xFF && data[i + 1] == marker)
            {
                return i;
            }
        }

        return -1;
    }
}
