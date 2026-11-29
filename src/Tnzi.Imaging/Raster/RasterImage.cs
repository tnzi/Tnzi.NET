namespace Tnzi.Imaging.Raster;

/// <summary>
/// 一张 RGBA 位图：宽、高，与按行排列的 <see cref="Rgba32"/> 像素。
/// </summary>
/// <remarks>
/// <para>
/// 只有一帧。动画 GIF / WebP 与多页 TIFF 解码时只取第一帧（页），这是本包对多帧输入的唯一口径：
/// 框架里的每一个用途（缩略图、遮挡编辑、读码、验证码）都只要一张静止画面，
/// 而多帧解码会让帧数变成一个由上传者决定的内存乘数。
/// </para>
/// <para>
/// 像素缓冲区是托管数组，不实现 <see cref="IDisposable"/>：没有非托管资源要释放，
/// 也没有借出的池化缓冲区要归还。处理操作（缩放、裁切、模糊……）一律返回新图，不改入参；
/// 只有 <see cref="this[int, int]"/>、<see cref="GetRowSpan"/>、<see cref="GetPixelSpan"/> 与 <c>RasterCanvas</c> 会就地写像素。
/// </para>
/// </remarks>
[ExperimentalApi(Reason = "The in-house raster engine is new; its surface may still grow and change as formats and operations are added")]
public sealed class RasterImage
{
    private readonly Rgba32[] _pixels;

    /// <summary>
    /// 新建一张全透明的图。
    /// </summary>
    /// <param name="width">宽度（像素），至少 1。</param>
    /// <param name="height">高度（像素），至少 1。</param>
    public RasterImage(int width, int height)
    {
        EnsureValidSize(width, height);

        Width = width;
        Height = height;
        _pixels = new Rgba32[(long)width * height];
    }

    /// <summary>
    /// 新建一张用指定颜色铺满的图。
    /// </summary>
    /// <param name="width">宽度（像素），至少 1。</param>
    /// <param name="height">高度（像素），至少 1。</param>
    /// <param name="background">底色。</param>
    public RasterImage(int width, int height, Rgba32 background)
    {
        EnsureValidSize(width, height);

        Width = width;
        Height = height;
        _pixels = GC.AllocateUninitializedArray<Rgba32>(width * height);
        _pixels.AsSpan().Fill(background);
    }

    /// <summary>
    /// 接管一块已经按行排好的像素缓冲区（解码器与处理操作用，避免再复制一遍）。
    /// </summary>
    /// <remarks>调用方此后不得再持有并修改 <paramref name="pixels"/>。</remarks>
    internal RasterImage(int width, int height, Rgba32[] pixels)
    {
        EnsureValidSize(width, height);
        Check.NotNull(pixels);

        if (pixels.Length != width * height)
        {
            throw new ArgumentException(
                $"The pixel buffer holds {pixels.Length} pixels but a {width}x{height} image needs {width * height}.",
                nameof(pixels));
        }

        Width = width;
        Height = height;
        _pixels = pixels;
    }

    /// <summary>宽度（像素）。</summary>
    public int Width { get; }

    /// <summary>高度（像素）。</summary>
    public int Height { get; }

    /// <summary>尺寸。</summary>
    public Size Size => new(Width, Height);

    /// <summary>整幅图的矩形（原点在左上角）。</summary>
    public Rectangle Bounds => new(0, 0, Width, Height);

    /// <summary>
    /// 读写一个像素。
    /// </summary>
    /// <param name="x">列，0 起。</param>
    /// <param name="y">行，0 起。</param>
    public Rgba32 this[int x, int y]
    {
        get => _pixels[IndexOf(x, y)];
        set => _pixels[IndexOf(x, y)] = value;
    }

    /// <summary>
    /// 一行像素（可写）。
    /// </summary>
    /// <param name="y">行，0 起。</param>
    public Span<Rgba32> GetRowSpan(int y)
    {
        if ((uint)y >= (uint)Height)
        {
            throw new ArgumentOutOfRangeException(nameof(y), y, $"Row must be within 0..{Height - 1}.");
        }

        return _pixels.AsSpan(y * Width, Width);
    }

    /// <summary>
    /// 全部像素（按行排列，可写）。
    /// </summary>
    public Span<Rgba32> GetPixelSpan() => _pixels;

    /// <summary>
    /// 复制一份。
    /// </summary>
    public RasterImage Clone() => new(Width, Height, (Rgba32[])_pixels.Clone());

    /// <summary>是否每个像素都完全不透明（编码器据此决定要不要写 alpha 通道）。</summary>
    public bool IsOpaque()
    {
        foreach (var pixel in _pixels)
        {
            if (pixel.A != 255)
            {
                return false;
            }
        }

        return true;
    }

    private int IndexOf(int x, int y)
    {
        if ((uint)x >= (uint)Width)
        {
            throw new ArgumentOutOfRangeException(nameof(x), x, $"Column must be within 0..{Width - 1}.");
        }

        if ((uint)y >= (uint)Height)
        {
            throw new ArgumentOutOfRangeException(nameof(y), y, $"Row must be within 0..{Height - 1}.");
        }

        return (y * Width) + x;
    }

    /// <summary>
    /// 宽高都至少为 1，且像素总数放得进一个数组。
    /// </summary>
    /// <remarks>
    /// 这里只防「造不出来」；「不该造」（解码像素上限）由 <see cref="ImageDecodeOptions"/> 在解码器读完文件头时判，
    /// 那时还没有分配任何与尺寸成正比的内存。
    /// </remarks>
    private static void EnsureValidSize(int width, int height)
    {
        Check.GreaterThan(width, 0);
        Check.GreaterThan(height, 0);

        if ((long)width * height > Array.MaxLength)
        {
            throw new ArgumentException($"A {width}x{height} image does not fit in a single pixel buffer.");
        }
    }
}
