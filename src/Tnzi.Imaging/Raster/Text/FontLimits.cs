namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// 字体解析的硬上限。字体目录里可以放任何东西，这些数字决定了一个恶意文件最多能让解析器做多少事、要多少内存。
/// </summary>
/// <remarks>
/// 每一个上限都远高于真实字体会用到的值（括号里是本机约 370 个字体文件实测的最大值），
/// 只用来挡住伪造的计数与长度，不会把正常字体拒之门外。
/// </remarks>
internal static class FontLimits
{
    /// <summary>
    /// 整个字体文件读进内存时的最大字节数（最大的 TrueType 中日韩字体约 30-60 MB）。
    /// </summary>
    /// <remarks>挡住「字体目录里放了一个几 GB 的文件，起名叫 .ttf」：超过这个大小的文件在读入之前就被拒绝。</remarks>
    public const long MaxFileBytes = 256L * 1024 * 1024;

    /// <summary>
    /// 一个 TrueType 集合（.ttc）最多声明多少个字面（实测最大 10）。
    /// </summary>
    /// <remarks>集合头里的字面数是 32 位的；声明一百万个字面的文件不能让扫描为每个字面读一遍表目录。</remarks>
    public const int MaxFacesPerCollection = 256;

    /// <summary>
    /// 一个字面的表目录最多多少条记录（实测最大 22）。
    /// </summary>
    public const int MaxTablesPerFace = 1024;

    /// <summary>
    /// 扫描时读入的 name 表最大字节数（实测最大约 16 KB）。
    /// </summary>
    /// <remarks>扫描只为拿家族名；一个声明了几百 MB 的 name 表不能让扫描真的读那么多。</remarks>
    public const int MaxNameTableBytes = 1024 * 1024;

    /// <summary>
    /// 扫描时读入的 OS/2 表前缀长度：版本 5 的完整表是 100 字节，用到的字段都在其中。
    /// </summary>
    public const int Os2PrefixBytes = 100;

    /// <summary>
    /// 一个字形（含组合字形展开后的全部分量）最多多少个轮廓点（实测 maxp 的最大值 1273）。
    /// </summary>
    /// <remarks>点数决定了解析时的分配；也挡住组合字形层层引用、把一个小文件放大成海量点的攻击。</remarks>
    public const int MaxGlyphPoints = 16384;

    /// <summary>
    /// 组合字形的最大嵌套深度（OpenType 规范 glyf 表 Composite Glyph Description 对此没有硬性规定，
    /// FreeType 等实现都设了上限；真实字体很少超过 2 层）。
    /// </summary>
    /// <remarks>挡住组合字形引用自身或互相引用造成的无穷递归与栈溢出。</remarks>
    public const int MaxCompositeDepth = 8;

    /// <summary>
    /// 解析一个字形时最多展开多少个分量引用（各层合计）。
    /// </summary>
    /// <remarks>
    /// 深度上限挡不住「扇出」：每层 100 个分量、8 层就是 100^8 次展开，而分量可以是不含任何点的空字形，
    /// 点数上限也拦不住。这个计数让一个字形的总工作量有界。
    /// </remarks>
    public const int MaxComponentsPerGlyph = 1024;

    /// <summary>
    /// 轮廓坐标的取值范围（字体单位）：glyf 规范里坐标与边界框都是 int16（FWORD），
    /// 简单字形的增量累加之后、组合字形的分量变换之后都必须落在这个范围里（实测真实字体最大约 3 em）。
    /// </summary>
    /// <remarks>
    /// 点数上限管不住坐标的大小：每层把分量放大近 2 倍的 8 层组合字形会把坐标放大 256 倍，
    /// 简单字形的增量也能一路累加到几亿。坐标越大，同样的曲线展平出来的折线段就越多。
    /// </remarks>
    public const int MinGlyphCoordinate = short.MinValue;

    /// <summary>轮廓坐标的上界（见 <see cref="MinGlyphCoordinate"/>）。</summary>
    public const int MaxGlyphCoordinate = short.MaxValue;

    /// <summary>
    /// 一个字形展平成折线之后最多多少个顶点（实测：字号 16384 时真实字体单个字形最多约 4500 个）。
    /// </summary>
    /// <remarks>
    /// 坐标有界之后，展平的段数仍随字号与曲线的弯曲程度增长：一条全是曲线外点的锯齿轮廓，每段二次曲线
    /// 都能展平成上千段，一个 33 KB 的字体就能让一个字形变成几千万个顶点，填充与描边随之耗尽内存。
    /// 这个预算在交给 <see cref="PathBuilder"/> 之前按它的展平公式估算并扣除，超出即拒绝这个字形。
    /// 整条文字路径的顶点数因此不超过「字数 × 这个值」，与调用方给的文字长度成正比。
    /// </remarks>
    public const int MaxFlattenedPointsPerGlyph = 65536;

    /// <summary>
    /// cmap 格式 12 的分组数上限（Unicode 一共 0x110000 个码位，互不重叠的分组不会比这更多）。
    /// </summary>
    public const int MaxCmapGroups = 0x110000;
}
