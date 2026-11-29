namespace Tnzi.Imaging.Tests;

/// <summary>
/// 解码像素上限的判定（解码器在分配之前调用它）。
/// </summary>
public class ImageDecodeOptionsTests
{
    [Fact]
    public void WithinTheLimit_Passes()
    {
        new ImageDecodeOptions { MaxPixels = 100 }.EnsureWithinLimit(10, 10);
    }

    [Fact]
    public void AboveTheLimit_ThrowsTheLimitException_WithTheDeclaredSize()
    {
        var ex = Should.Throw<ImageDecodeLimitExceededException>(() => new ImageDecodeOptions { MaxPixels = 99 }.EnsureWithinLimit(10, 10));

        ex.Width.ShouldBe(10);
        ex.Height.ShouldBe(10);
        ex.Pixels.ShouldBe(100);
        ex.Limit.ShouldBe(99);
        ex.HttpStatusCode.ShouldBe(400);
    }

    [Fact]
    public void Unlimited_StillRefusesWhatCannotFitInOneArray()
    {
        Should.Throw<ImageDecodeLimitExceededException>(() => new ImageDecodeOptions { MaxPixels = 0 }.EnsureWithinLimit(65_535, 65_535));
        Should.Throw<ImageDecodeLimitExceededException>(() => new ImageDecodeOptions { MaxPixels = 0 }.EnsureWithinLimit(uint.MaxValue, 1));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, 0)]
    [InlineData(-1, 10)]
    public void NonPositiveSize_IsCorruptContent(long width, long height)
    {
        Should.Throw<InvalidImageContentException>(() => ImageDecodeOptions.Default.EnsureWithinLimit(width, height));
    }

    [Fact]
    public void Defaults_AreTheDocumentedOnes()
    {
        ImageDecodeOptions.Default.MaxPixels.ShouldBe(ImageDecodeOptions.DefaultMaxPixels);
        ImageDecodeOptions.Default.AutoOrient.ShouldBeTrue();
    }
}
