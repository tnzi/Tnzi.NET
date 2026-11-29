namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 解码过程中观察到的码流特性（测试用：证明样本确实覆盖了某个变换、颜色缓存或回溯）。
/// </summary>
/// <remarks>每次解码新建一个，可选传入；生产路径传 null，不记录任何东西。</remarks>
internal sealed class Vp8LFeatures
{
    /// <summary>按码流顺序读到的变换。</summary>
    public List<Vp8LTransformType> Transforms { get; } = [];

    /// <summary>颜色索引变换的调色板大小（没有这个变换时为 0）。</summary>
    public int ColorTableSize { get; set; }

    /// <summary>主图的颜色缓存位数（0 = 不用缓存）。</summary>
    public int ColorCacheBits { get; set; }

    /// <summary>主图的前缀码组数（大于 1 即用了熵图像 / 元前缀码）。</summary>
    public int PrefixCodeGroups { get; set; }

    /// <summary>主图里回溯（LZ77 复制）的次数。</summary>
    public long BackwardReferences { get; set; }

    /// <summary>主图里来自颜色缓存的像素数。</summary>
    public long ColorCacheHits { get; set; }
}
