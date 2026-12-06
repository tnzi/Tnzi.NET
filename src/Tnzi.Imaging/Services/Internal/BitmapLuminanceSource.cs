using ZXing;

namespace Tnzi.Imaging.Services;

/// <summary>
/// 把一块 8 位灰度像素交给 ZXing。
/// </summary>
/// <remarks>
/// <para>
/// ★ <b>手写而不引 ZXing 的图像库绑定包</b>：亮度直接取自本包的位图
/// （<c>RasterProcessing.ToLuminance</c>），绑定包替我们做的事只有这十几行：把像素抄进一个字节数组。
/// </para>
/// <para>
/// 继承 <see cref="BaseLuminanceSource"/> 而不是直接实现 <see cref="LuminanceSource"/>：
/// 裁切、旋转、反相都由基类按 <see cref="CreateLuminanceSource"/> 派生出来，
/// 而解码器的 <c>AutoRotate</c> / <c>TryInverted</c> 正是靠这几个操作工作的 ——
/// 不给它们实现，倒置和反相的码就静默读不出来。
/// </para>
/// <para>
/// <see cref="FromImage"/> 与 <see cref="Upscale"/> 直接写基类自己的数组：基类接收外来数组的构造函数会再复制一份，
/// 在读码允许的最大输入（7200 万像素）上就是多出 72 MB。
/// </para>
/// </remarks>
internal sealed class BitmapLuminanceSource : BaseLuminanceSource
{
    /// <summary>用一块灰度像素初始化（复制一份）。</summary>
    /// <param name="luminances">逐行排列的 8 位灰度值，长度必须是 <paramref name="width"/> × <paramref name="height"/>。</param>
    /// <param name="width">宽度（像素）。</param>
    /// <param name="height">高度（像素）。</param>
    public BitmapLuminanceSource(byte[] luminances, int width, int height)
        : base(luminances, width, height)
    {
    }

    /// <summary>分配一块空的灰度平面，由工厂方法填写。</summary>
    private BitmapLuminanceSource(int width, int height)
        : base(width, height)
    {
    }

    /// <summary>
    /// 取一张图的亮度（BT.709，与 <see cref="RasterProcessing.ToLuminance(RasterImage)"/> 逐字节相同）。
    /// </summary>
    /// <param name="image">源图；返回后调用方可以放掉它，亮度源不引用它。</param>
    public static BitmapLuminanceSource FromImage(RasterImage image)
    {
        Check.NotNull(image);

        var source = new BitmapLuminanceSource(image.Width, image.Height);
        RasterProcessing.ToLuminance(image, source.luminances);
        return source;
    }

    /// <summary>
    /// 最近邻整数倍放大：每个亮度值复制成 <paramref name="factor"/> × <paramref name="factor"/> 的块。
    /// </summary>
    /// <param name="factor">放大倍数，至少 1。</param>
    /// <param name="cancellationToken">每个源行检查一次。</param>
    /// <returns>新的亮度源，宽高各乘以 <paramref name="factor"/>。</returns>
    /// <remarks>
    /// 与先用 <see cref="RasterProcessing.Resize"/>（<see cref="ResamplingFilter.NearestNeighbor"/>）放大原图再取亮度的结果逐字节相同：
    /// 那里输出像素 i 取源像素 floor((2i + 1)·n / (2·n·f)) = floor(i / f)。在亮度平面上做，放大那一级只占每像素 1 字节，而不是 4 + 1。
    /// 输出尺寸由调用方先按像素上限判过。
    /// </remarks>
    public BitmapLuminanceSource Upscale(int factor, CancellationToken cancellationToken)
    {
        Check.GreaterThan(factor, 0);

        var width = Width * factor;
        var result = new BitmapLuminanceSource(width, Height * factor);
        var target = result.luminances;

        for (var y = 0; y < Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var sourceRow = luminances.AsSpan(y * Width, Width);
            var firstRow = target.AsSpan(y * factor * width, width);
            for (var x = 0; x < sourceRow.Length; x++)
            {
                firstRow.Slice(x * factor, factor).Fill(sourceRow[x]);
            }

            for (var repeat = 1; repeat < factor; repeat++)
            {
                firstRow.CopyTo(target.AsSpan(((y * factor) + repeat) * width, width));
            }
        }

        return result;
    }

    /// <inheritdoc />
    protected override LuminanceSource CreateLuminanceSource(byte[] newLuminances, int width, int height)
        => new BitmapLuminanceSource(newLuminances, width, height);
}
