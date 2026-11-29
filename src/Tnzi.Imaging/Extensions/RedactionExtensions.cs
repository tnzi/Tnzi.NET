namespace Tnzi.Imaging.Extensions;

/// <summary>
/// 遮挡与模糊：把画面里指向某个人的那一块处理掉。
/// </summary>
/// <remarks>
/// <para>
/// 与本包其余扩展（缩放、水印、缩略图）不同，这里两个方法<b>不是同一类操作</b>：
/// <see cref="Redact(RasterImage, Rectangle, Rgba32?)"/> 抹掉信息，
/// <see cref="BlurRegion(RasterImage, Rectangle, float)"/> 只是让它不那么扎眼。
/// 把后者当成前者用，是这一带最常见也最贵的错误：详见各自的说明。
/// </para>
/// <para>
/// 图只有一帧（解码时只取第一帧），所以「遮住了首帧、动画从第二帧起把被遮内容重新播放出来」这种失效不存在。
/// </para>
/// </remarks>
public static class RedactionExtensions
{
    /// <summary>
    /// 用不透明实色覆盖一块区域，<b>被覆盖的像素不可恢复</b>。
    /// </summary>
    /// <param name="image">图片。</param>
    /// <param name="region">要遮挡的像素矩形。</param>
    /// <param name="fill">填充色；默认黑色。</param>
    /// <returns>处理后的新图（不修改入参）。</returns>
    /// <remarks>
    /// <para>
    /// 直接改写像素，<b>不是叠一层不透明矩形</b>。位图上两者看起来一样，
    /// 但只要产物还会被再处理一道（转格式、抽图层、被别的工具打开），叠加层就可能被剥掉，
    /// 而被遮的内容一直在那儿。这个区别在 PDF 与 SVG 上更致命，位图上按同一条纪律做。
    /// </para>
    /// <para>
    /// 填充色的 alpha 原样写入（不与原像素混合）：半透明的「遮挡」会让原像素透出来，所以一律覆盖。
    /// 区域超出图像边界会被裁到边界内；完全落在图外则原样返回。
    /// </para>
    /// </remarks>
    public static RasterImage Redact(this RasterImage image, Rectangle region, Rgba32? fill = null)
        => image.Redact([region], fill);

    /// <summary>
    /// 一次遮挡多块区域。
    /// </summary>
    /// <param name="image">图片。</param>
    /// <param name="regions">要遮挡的像素矩形集合。</param>
    /// <param name="fill">填充色；默认黑色。</param>
    /// <returns>处理后的新图（不修改入参）。</returns>
    /// <remarks>
    /// 先把全部矩形裁到图内，再逐行合并成不相交的区间，每个像素至多写一次：
    /// 代价与「图的高度 × 矩形数 + 被遮的像素数」成正比，而不是「矩形数 × 面积」
    /// （一千个重叠的整图矩形与一个整图矩形花的时间相同）。
    /// </remarks>
    public static RasterImage Redact(this RasterImage image, IEnumerable<Rectangle> regions, Rgba32? fill = null)
    {
        Check.NotNull(image);
        Check.NotNull(regions);

        var pixel = fill ?? Rgba32.Black;
        var clone = image.Clone();

        var clipped = regions
            .Select(region => ClipToImage(region, clone.Width, clone.Height))
            .Where(region => region.Width > 0 && region.Height > 0)
            .OrderBy(region => region.Top)
            .ToArray();
        if (clipped.Length == 0)
        {
            return clone;
        }

        var active = new List<Rectangle>(clipped.Length);
        var spans = new List<(int Left, int Right)>(clipped.Length);
        var next = 0;

        for (var y = clipped[0].Top; y < clone.Height && (next < clipped.Length || active.Count > 0); y++)
        {
            active.RemoveAll(region => region.Bottom <= y);
            while (next < clipped.Length && clipped[next].Top == y)
            {
                active.Add(clipped[next++]);
            }

            if (active.Count == 0)
            {
                continue;
            }

            spans.Clear();
            foreach (var region in active)
            {
                spans.Add((region.Left, region.Right));
            }

            spans.Sort();
            var row = clone.GetRowSpan(y);
            var (left, right) = spans[0];
            for (var i = 1; i < spans.Count; i++)
            {
                if (spans[i].Left <= right)
                {
                    right = Math.Max(right, spans[i].Right);
                    continue;
                }

                row[left..right].Fill(pixel);
                (left, right) = spans[i];
            }

            row[left..right].Fill(pixel);
        }

        return clone;
    }

    /// <summary>
    /// 高斯模糊一块区域。
    /// </summary>
    /// <param name="image">图片。</param>
    /// <param name="region">要模糊的像素矩形；超出边界的部分裁掉。</param>
    /// <param name="sigma">模糊强度，越大越糊；默认 12。</param>
    /// <returns>处理后的新图（不修改入参）。</returns>
    /// <remarks>
    /// ★ <b>模糊不是遮挡。</b>取值空间有限的内容（文字、车牌、门牌号）可以被还原：
    /// 枚举候选、按同样参数模糊一遍、比对哪个最接近就行。公开案例里这么做成功过不止一次。
    /// <para>
    /// 它的正当用途是<b>降低意外暴露</b>：先给一张糊的首屏，由查看者主动确认后再完整渲染。
    /// 那保护的是查看者的眼睛，不是画面里的人。要保护画面里的人，用
    /// <see cref="Redact(RasterImage, Rectangle, Rgba32?)"/>。
    /// </para>
    /// <para>
    /// 只在选区内采样、只改写选区内的像素：选区外的内容不会被「晕」进来，也不会被改动。
    /// sigma 大于选区能支撑的程度时，卷积核按选区收窄，效果接近选区均色，不会安静地什么都不做。
    /// </para>
    /// </remarks>
    public static RasterImage BlurRegion(this RasterImage image, Rectangle region, float sigma = 12f)
    {
        Check.NotNull(image);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sigma);

        var clipped = ClipToImage(region, image.Width, image.Height);
        if (clipped.Width <= 0 || clipped.Height <= 0)
        {
            return image.Clone();
        }

        return RasterProcessing.GaussianBlur(image, sigma, clipped);
    }

    /// <summary>
    /// 高斯模糊整幅图（模糊化首屏用）。
    /// </summary>
    /// <param name="image">图片。</param>
    /// <param name="sigma">模糊强度，越大越糊；默认 12。</param>
    /// <returns>处理后的新图（不修改入参）。</returns>
    public static RasterImage Blur(this RasterImage image, float sigma = 12f)
    {
        Check.NotNull(image);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sigma);

        return RasterProcessing.GaussianBlur(image, sigma);
    }

    /// <summary>
    /// 把矩形裁到图像边界内，右、下边界按 64 位算。
    /// </summary>
    /// <remarks>
    /// <see cref="Rectangle.Intersect(Rectangle, Rectangle)"/> 用 32 位加法算 <c>X + Width</c>：
    /// 宽或高接近 <see cref="int.MaxValue"/> 的矩形会溢出成负数，交集变成空矩形，于是一次遮挡「什么都没涂」也不报错。
    /// 「以为遮住了其实没有」是这一带最贵的失效，所以这里不借助它。
    /// </remarks>
    private static Rectangle ClipToImage(Rectangle region, int width, int height)
    {
        var left = Math.Max(0L, region.X);
        var top = Math.Max(0L, region.Y);
        var right = Math.Min((long)width, (long)region.X + Math.Max(0, region.Width));
        var bottom = Math.Min((long)height, (long)region.Y + Math.Max(0, region.Height));

        return right <= left || bottom <= top
            ? Rectangle.Empty
            : Rectangle.FromLTRB((int)left, (int)top, (int)right, (int)bottom);
    }
}
