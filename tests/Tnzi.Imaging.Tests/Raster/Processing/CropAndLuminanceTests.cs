namespace Tnzi.Imaging.Tests;

/// <summary>
/// 裁切与亮度提取。
/// </summary>
public class CropAndLuminanceTests
{
    [Fact]
    public void Crop_CopiesExactlyTheRegion()
    {
        var source = ProcessingSamples.Pattern(20, 15, alpha: 33);

        var result = RasterProcessing.Crop(source, new Rectangle(3, 4, 9, 6));

        result.Width.ShouldBe(9);
        result.Height.ShouldBe(6);
        for (var y = 0; y < 6; y++)
        {
            for (var x = 0; x < 9; x++)
            {
                result[x, y].ShouldBe(source[x + 3, y + 4]);
            }
        }

        // 新图，不与源共享像素。
        result[0, 0] = Rgba32.White;
        source[3, 4].ShouldNotBe(Rgba32.White);
    }

    [Fact]
    public void Crop_WholeImage_IsACopy()
    {
        var source = ProcessingSamples.Pattern(7, 5);

        RasterProcessing.Crop(source, source.Bounds).GetPixelSpan().ToArray().ShouldBe(source.GetPixelSpan().ToArray());
    }

    [Theory]
    [InlineData(-1, 0, 5, 5)]
    [InlineData(0, -1, 5, 5)]
    [InlineData(16, 0, 5, 5)]
    [InlineData(0, 11, 5, 5)]
    [InlineData(0, 0, 0, 5)]
    [InlineData(0, 0, 5, 0)]
    [InlineData(2, 2, -1, 3)]
    [InlineData(10, 0, int.MaxValue, 5)]
    [InlineData(0, 10, 5, int.MaxValue)]
    public void Crop_RejectsRegionsThatAreEmptyOrOutsideTheImage(int x, int y, int width, int height)
    {
        var source = new RasterImage(20, 15);

        Should.Throw<ArgumentOutOfRangeException>(() => RasterProcessing.Crop(source, new Rectangle(x, y, width, height)));
    }

    [Fact]
    public void ToLuminance_FollowsBt709_RoundedHalfUp()
    {
        // 每个通道取 0, 5, 10, ..., 255：覆盖 14 万种组合，其中包括恰好落在 .5 上的。
        var values = Enumerable.Range(0, 52).Select(i => (byte)(i * 5)).ToArray();
        var image = new RasterImage(values.Length * values.Length, values.Length);
        for (var b = 0; b < values.Length; b++)
        {
            for (var g = 0; g < values.Length; g++)
            {
                for (var r = 0; r < values.Length; r++)
                {
                    image[(g * values.Length) + r, b] = new Rgba32(values[r], values[g], values[b], (byte)(r * 3));
                }
            }
        }

        var luminance = RasterProcessing.ToLuminance(image);

        luminance.Length.ShouldBe(image.Width * image.Height);
        var pixels = image.GetPixelSpan().ToArray();
        var halfway = 0;
        for (var i = 0; i < pixels.Length; i++)
        {
            var p = pixels[i];
            var exact = (0.2126m * p.R) + (0.7152m * p.G) + (0.0722m * p.B);
            halfway += exact - decimal.Truncate(exact) == 0.5m ? 1 : 0;
            luminance[i].ShouldBe((byte)Math.Round(exact, MidpointRounding.AwayFromZero), $"pixel {p}");
        }

        halfway.ShouldBeGreaterThan(0, "the sample should include values that sit exactly on .5");
    }

    [Fact]
    public void ToLuminance_IgnoresAlpha()
    {
        var image = new RasterImage(2, 1);
        image[0, 0] = new Rgba32(100, 150, 200, 255);
        image[1, 0] = new Rgba32(100, 150, 200, 0);

        var luminance = RasterProcessing.ToLuminance(image);

        luminance[0].ShouldBe(luminance[1]);
    }
}
