using Tnzi.Imaging.Raster.Codecs;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// EXIF / TIFF 方向标记的八种变换。
/// </summary>
/// <remarks>
/// 用一张 3×2 的图，每个像素的红色通道是它的存储序号；按 TIFF 6.0 对每个标记的文字定义
/// （「第 0 行在画面的哪一边、第 0 列在画面的哪一边」）手写出期望的显示结果逐个比对。
/// </remarks>
public class OrientationTransformTests
{
    // 存储方向：
    //   0 1 2
    //   3 4 5
    private static RasterImage Numbered()
    {
        var image = new RasterImage(3, 2);
        for (var i = 0; i < 6; i++)
        {
            image[i % 3, i / 3] = new Rgba32((byte)i, 0, 0);
        }

        return image;
    }

    [Theory]
    [InlineData(1, 3, 2, new[] { 0, 1, 2, 3, 4, 5 })]
    [InlineData(2, 3, 2, new[] { 2, 1, 0, 5, 4, 3 })]
    [InlineData(3, 3, 2, new[] { 5, 4, 3, 2, 1, 0 })]
    [InlineData(4, 3, 2, new[] { 3, 4, 5, 0, 1, 2 })]
    [InlineData(5, 2, 3, new[] { 0, 3, 1, 4, 2, 5 })]
    [InlineData(6, 2, 3, new[] { 3, 0, 4, 1, 5, 2 })]
    [InlineData(7, 2, 3, new[] { 5, 2, 4, 1, 3, 0 })]
    [InlineData(8, 2, 3, new[] { 2, 5, 1, 4, 0, 3 })]
    public void EachOrientation_ProducesTheDisplayedLayout(int orientation, int width, int height, int[] expected)
    {
        var result = OrientationTransform.Apply(Numbered(), orientation);

        result.Width.ShouldBe(width);
        result.Height.ShouldBe(height);
        result.GetPixelSpan().ToArray().Select(p => (int)p.R).ToArray().ShouldBe(expected);
        OrientationTransform.SwapsDimensions(orientation).ShouldBe(orientation >= 5);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    [InlineData(-3)]
    public void OutOfRangeValues_LeaveTheImageAlone(int orientation)
    {
        var image = Numbered();
        OrientationTransform.Apply(image, orientation).ShouldBeSameAs(image);
    }
}
