namespace Tnzi.Imaging.Tests;

/// <summary>
/// 位图类型本身：尺寸校验、像素读写、复制不共享缓冲区。
/// </summary>
public class RasterImageTests
{
    [Fact]
    public void NewImage_IsTransparent_AndFilledImage_HasTheBackground()
    {
        new RasterImage(3, 2)[2, 1].ShouldBe(Rgba32.Transparent);
        new RasterImage(3, 2, Rgba32.White)[2, 1].ShouldBe(Rgba32.White);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(-5, 5)]
    public void NonPositiveSize_Throws(int width, int height)
    {
        Should.Throw<ArgumentException>(() => new RasterImage(width, height));
    }

    [Fact]
    public void SizeThatCannotFitInOneArray_ThrowsBeforeAllocating()
    {
        Should.Throw<ArgumentException>(() => new RasterImage(100_000, 100_000));
    }

    [Fact]
    public void Indexer_And_Rows_AddressTheSamePixel()
    {
        var image = new RasterImage(4, 3);
        image.GetRowSpan(2)[1] = Rgba32.Black;

        image[1, 2].ShouldBe(Rgba32.Black);
        image.GetPixelSpan()[(2 * 4) + 1].ShouldBe(Rgba32.Black);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(4, 0)]
    [InlineData(0, 3)]
    public void OutOfBoundsAccess_Throws(int x, int y)
    {
        var image = new RasterImage(4, 3);
        Should.Throw<ArgumentOutOfRangeException>(() => image[x, y]);
    }

    [Fact]
    public void Clone_DoesNotShareThePixelBuffer()
    {
        var image = new RasterImage(2, 2, Rgba32.White);
        var clone = image.Clone();
        clone[0, 0] = Rgba32.Black;

        image[0, 0].ShouldBe(Rgba32.White);
    }

    [Fact]
    public void IsOpaque_LooksAtEveryPixel()
    {
        var image = new RasterImage(5, 5, Rgba32.White);
        image.IsOpaque().ShouldBeTrue();

        image[4, 4] = Rgba32.White.WithAlpha(0.99f);
        image.IsOpaque().ShouldBeFalse();
    }
}
