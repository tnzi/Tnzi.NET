namespace Tnzi.Imaging.Raster;

/// <summary>
/// 像素处理：缩放、裁切、高斯模糊、亮度提取。
/// </summary>
/// <remarks>
/// <para>每个操作都返回新图（或新数组），从不修改入参；无状态、线程安全。</para>
/// <para>
/// 开销都有界：缩放的开销约为（源像素 + 输出像素）× 一个常数核宽（极端缩小先做整数倍块平均），
/// 模糊的开销与 sigma 无关（大 sigma 用三次盒式模糊近似）。除了结果图，以及精确核模糊时选区的一份取样副本、
/// 极端缩小时块平均后的小图，中间缓冲都有固定上限，不随图的宽高比（一张 4000 万 × 1 的图与同样像素数的方图一样）或参数增长。
/// 耗时的操作都接受 <see cref="CancellationToken"/>，至少每行检查一次。
/// </para>
/// </remarks>
[ExperimentalApi(Reason = "The in-house raster engine is new; its surface may still grow and change as formats and operations are added")]
public static class RasterProcessing
{
    /// <summary>BT.709 亮度系数，放大 10000 倍后用整数算，保证四舍五入是精确的（ITU-R BT.709-6 第 3.2 项）。</summary>
    private const int LumaRed = 2126;

    /// <summary>BT.709 绿色系数（× 10000）。</summary>
    private const int LumaGreen = 7152;

    /// <summary>BT.709 蓝色系数（× 10000）。</summary>
    private const int LumaBlue = 722;

    /// <summary>亮度系数的放大倍数；加上它的一半再整除即四舍五入。</summary>
    private const int LumaScale = 10000;

    /// <summary>
    /// 有效 sigma 的上限（像素）：σ = 64 早已糊到看不出任何内容（3σ 接近两百像素）；更大的值按 64 处理。
    /// 模糊的开销与 sigma 无关，这个上限只是让「再大也没有意义」的请求落在一个确定的结果上，并让盒宽与缓冲有界。
    /// </summary>
    internal const float MaxGaussianSigma = 64f;

    /// <summary>
    /// 缩放到指定尺寸（不保持宽高比；要保持请调用方先算好尺寸）。
    /// </summary>
    /// <param name="source">源图。</param>
    /// <param name="width">输出宽度，至少 1。</param>
    /// <param name="height">输出高度，至少 1。</param>
    /// <param name="filter">重采样滤波器，默认双三次（Catmull-Rom）。</param>
    /// <param name="cancellationToken">每个输出行检查一次。</param>
    /// <returns>新图。</returns>
    /// <remarks>
    /// <para>
    /// 双三次：两遍可分离卷积，缩小时核宽随倍数放大（抗锯齿），预乘 alpha，边缘像素向外延伸，结果取整夹到 0..255。
    /// 某个方向缩小超过 16 倍时，先在那个方向上做整数倍的块平均，把剩下的倍数降到 8～16 再做 Catmull-Rom：
    /// 否则窗口长度约为 4 倍的缩小倍数，一张 1×4000 万的图缩到 1×1，纵向窗口与缓冲就是 4000 万行。
    /// </para>
    /// <para>最近邻：整数倍放大是精确的块复制。尺寸不变时直接返回副本。</para>
    /// </remarks>
    public static RasterImage Resize(RasterImage source, int width, int height, ResamplingFilter filter = ResamplingFilter.Bicubic, CancellationToken cancellationToken = default)
    {
        Check.NotNull(source);
        Check.GreaterThan(width, 0);
        Check.GreaterThan(height, 0);

        if (!Enum.IsDefined(filter))
        {
            throw new ArgumentOutOfRangeException(nameof(filter), filter, "Unknown resampling filter.");
        }

        if (width == source.Width && height == source.Height)
        {
            return source.Clone();
        }

        // 输出尺寸由调用方决定；造不出来的（像素数超出单个数组）由 RasterImage 的构造函数拒绝，
        // 而且在任何权重表或中间缓冲分配之前。
        var destination = new RasterImage(width, height);

        if (filter == ResamplingFilter.NearestNeighbor)
        {
            ResizeNearest(source, destination, cancellationToken);
            return destination;
        }

        var shrinkX = BoxShrink.Factor(source.Width, width);
        var shrinkY = BoxShrink.Factor(source.Height, height);
        var input = shrinkX > 1 || shrinkY > 1 ? BoxShrink.Apply(source, shrinkX, shrinkY, cancellationToken) : source;

        var horizontal = new CatmullRomAxis(input.Width, width);
        var vertical = new CatmullRomAxis(input.Height, height);
        SeparableConvolution.Apply(input, input.Bounds, horizontal, vertical, destination, Point.Empty, cancellationToken);
        return destination;
    }

    /// <summary>
    /// 裁出一个矩形。
    /// </summary>
    /// <param name="source">源图。</param>
    /// <param name="region">要保留的矩形，必须非空且整个落在图内。</param>
    /// <returns>新图。</returns>
    /// <exception cref="ArgumentOutOfRangeException">矩形为空或越出图像边界。</exception>
    /// <remarks>
    /// 越界直接拒绝而不是裁到边界：这一层的调用方手里已经是像素坐标，越界意味着坐标算错了，
    /// 悄悄裁一下会让错误变成一张「差不多对」的图。
    /// </remarks>
    public static RasterImage Crop(RasterImage source, Rectangle region)
    {
        Check.NotNull(source);
        EnsureWithin(source, region, allowEmpty: false);

        var pixels = GC.AllocateUninitializedArray<Rgba32>(region.Width * region.Height);
        for (var y = 0; y < region.Height; y++)
        {
            source.GetRowSpan(region.Y + y).Slice(region.X, region.Width).CopyTo(pixels.AsSpan(y * region.Width, region.Width));
        }

        return new RasterImage(region.Width, region.Height, pixels);
    }

    /// <summary>
    /// 高斯模糊整幅图或其中一个矩形。
    /// </summary>
    /// <param name="source">源图。</param>
    /// <param name="sigma">标准差（像素），必须为正的有限数；超过 64 的按 64 处理。</param>
    /// <param name="region">
    /// 只模糊这个矩形，必须整个落在图内；为 <c>null</c> 时模糊整幅图。空矩形什么都不做（仍返回副本）。
    /// </param>
    /// <param name="cancellationToken">至少每行检查一次。</param>
    /// <returns>新图：矩形以内是模糊结果，以外与源图逐像素相同。</returns>
    /// <remarks>规则见 <see cref="GaussianBlur(RasterImage, float, IReadOnlyList{Rectangle}, CancellationToken)"/>。</remarks>
    public static RasterImage GaussianBlur(RasterImage source, float sigma, Rectangle? region = null, CancellationToken cancellationToken = default)
    {
        Check.NotNull(source);
        return GaussianBlur(source, sigma, [region ?? source.Bounds], cancellationToken);
    }

    /// <summary>
    /// 在同一张副本上依次高斯模糊若干矩形。
    /// </summary>
    /// <param name="source">源图，不会被修改。</param>
    /// <param name="sigma">标准差（像素），必须为正的有限数；超过 64 的按 64 处理。</param>
    /// <param name="regions">要模糊的矩形，每个都必须整个落在图内（任何一个越界都在动手之前拒绝）；空矩形跳过。</param>
    /// <param name="cancellationToken">至少每行检查一次。</param>
    /// <returns>新图：各矩形以内是模糊结果，以外与源图逐像素相同。</returns>
    /// <remarks>
    /// <para>
    /// 只复制一次源图，所有矩形在这份副本上按顺序处理：每个矩形一份整图副本的话，几百个小矩形就是几百份整图的分配。
    /// 重叠的矩形，后一个看到的是前一个已经模糊过的像素。
    /// </para>
    /// <para>
    /// 每个矩形只在自己以内取样（落到矩形外的取样点读矩形边缘的像素），也只写自己以内的像素：
    /// 矩形外的内容不会被「糊进」矩形里，矩形外的像素一个都不改。核比矩形宽时照样成立，不会因为 sigma 相对选区太大而抛异常。
    /// 预乘 alpha，透明像素的颜色不会渗进相邻像素。
    /// </para>
    /// <para>
    /// σ &lt; 3 用精确的离散高斯核（核宽 2·ceil(3σ) + 1，至多 19）；σ ≥ 3 用三次盒式模糊近似（见 <see cref="BoxBlur"/>），
    /// 每像素的开销与 sigma 无关，与精确核的差异在 8 位输出上只有几级。
    /// </para>
    /// </remarks>
    public static RasterImage GaussianBlur(RasterImage source, float sigma, IReadOnlyList<Rectangle> regions, CancellationToken cancellationToken = default)
    {
        Check.NotNull(source);
        Check.NotNull(regions);
        if (!(sigma > 0f) || !float.IsFinite(sigma))
        {
            throw new ArgumentOutOfRangeException(nameof(sigma), sigma, "The blur sigma must be a positive finite number.");
        }

        foreach (var region in regions)
        {
            EnsureWithin(source, region, allowEmpty: true);
        }

        var effectiveSigma = Math.Min(sigma, MaxGaussianSigma);
        var result = source.Clone();
        foreach (var region in regions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (region.Width > 0 && region.Height > 0)
            {
                BlurRegion(result, region, effectiveSigma, cancellationToken);
            }
        }

        return result;
    }

    /// <summary>
    /// 每个像素一个字节的亮度（ITU-R BT.709：0.2126 R + 0.7152 G + 0.0722 B，按 8 位 sRGB 值直接算，四舍五入）。
    /// </summary>
    /// <param name="source">源图。</param>
    /// <returns>按行排列的亮度，长度为宽 × 高。alpha 不参与。</returns>
    /// <remarks>
    /// 读码器（ZXing 的亮度源）吃的就是这个格式。不做 sRGB 线性化：读码只需要明暗的相对顺序，
    /// 线性化只会多出每像素三次查表。
    /// </remarks>
    public static byte[] ToLuminance(RasterImage source)
    {
        Check.NotNull(source);

        var luminance = GC.AllocateUninitializedArray<byte>(source.Width * source.Height);
        ToLuminance(source, luminance);
        return luminance;
    }

    /// <summary>
    /// 与 <see cref="ToLuminance(RasterImage)"/> 相同，写进调用方给的缓冲区（读码器直接写进 ZXing 亮度源自己的数组，省一份拷贝）。
    /// </summary>
    /// <param name="source">源图。</param>
    /// <param name="destination">长度恰为宽 × 高。</param>
    internal static void ToLuminance(RasterImage source, Span<byte> destination)
    {
        var pixels = source.GetPixelSpan();
        if (destination.Length != pixels.Length)
        {
            throw new ArgumentException($"The destination holds {destination.Length} bytes but the image has {pixels.Length} pixels.", nameof(destination));
        }

        for (var i = 0; i < pixels.Length; i++)
        {
            var p = pixels[i];
            destination[i] = (byte)(((LumaRed * p.R) + (LumaGreen * p.G) + (LumaBlue * p.B) + (LumaScale / 2)) / LumaScale);
        }
    }

    /// <summary>
    /// 最近邻缩放：输出像素 i 取源像素 floor((i + 0.5)·源/输出)。
    /// </summary>
    /// <remarks>
    /// 用整数算 floor((2i + 1)·源 / (2·输出))，没有浮点舍入：整数倍放大时每个源像素恰好复制成 n×n 的块，
    /// 不会因为某个中心点算成 2.9999 而错一列。
    /// </remarks>
    private static void ResizeNearest(RasterImage source, RasterImage destination, CancellationToken cancellationToken)
    {
        var columns = new int[destination.Width];
        for (var x = 0; x < columns.Length; x++)
        {
            columns[x] = NearestSourceIndex(x, source.Width, destination.Width);
        }

        for (var y = 0; y < destination.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sourceRow = source.GetRowSpan(NearestSourceIndex(y, source.Height, destination.Height));
            var targetRow = destination.GetRowSpan(y);
            for (var x = 0; x < targetRow.Length; x++)
            {
                targetRow[x] = sourceRow[columns[x]];
            }
        }
    }

    /// <summary>
    /// 就地模糊 <paramref name="image"/> 里的一个非空矩形。
    /// </summary>
    /// <remarks>
    /// 精确核这条路从矩形的一份拷贝取样（卷积按列带多次读源行，不能边读边写同一张图）；拷贝只有矩形那么大。
    /// 盒式模糊本身就是就地、流式的，不需要拷贝。
    /// </remarks>
    private static void BlurRegion(RasterImage image, Rectangle region, float sigma, CancellationToken cancellationToken)
    {
        if (sigma >= BoxBlur.MinSigma)
        {
            BoxBlur.Apply(image, region, sigma, cancellationToken);
            return;
        }

        var samples = Crop(image, region);
        var horizontal = new GaussianAxis(region.Width, sigma);
        var vertical = region.Height == region.Width ? horizontal : new GaussianAxis(region.Height, sigma);
        SeparableConvolution.Apply(samples, samples.Bounds, horizontal, vertical, image, region.Location, cancellationToken);
    }

    private static int NearestSourceIndex(int outputIndex, int sourceLength, int outputLength) =>
        (int)((((2L * outputIndex) + 1) * sourceLength) / (2L * outputLength));

    /// <summary>
    /// 矩形整个落在图内（用 long 算右、下边界：<see cref="Rectangle.Right"/> 是 int 加法，X + Width 可能溢出成负数而骗过比较）。
    /// </summary>
    private static void EnsureWithin(RasterImage image, Rectangle region, bool allowEmpty)
    {
        var minimumSize = allowEmpty ? 0 : 1;
        if (region.X < 0 || region.Y < 0 || region.Width < minimumSize || region.Height < minimumSize
            || (long)region.X + region.Width > image.Width || (long)region.Y + region.Height > image.Height)
        {
            throw new ArgumentOutOfRangeException(
                nameof(region),
                region,
                $"The region must be {(allowEmpty ? string.Empty : "non-empty and ")}lie within the {image.Width}x{image.Height} image.");
        }
    }
}
