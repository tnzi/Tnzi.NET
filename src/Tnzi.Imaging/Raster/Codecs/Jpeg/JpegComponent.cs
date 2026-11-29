namespace Tnzi.Imaging.Raster.Codecs.Jpeg;

/// <summary>
/// 帧里的一个颜色分量：帧头声明的采样因子与量化表，以及由已校验的图片尺寸推出的块布局和解码缓冲区。
/// </summary>
/// <remarks>
/// 每次解码新建一份，不跨调用共享（解码器本身无状态）。
/// </remarks>
internal sealed class JpegComponent
{
    /// <summary>采样因子的上下限（B.2.2：H 与 V 都在 1-4）。</summary>
    public const int MinSamplingFactor = 1;

    /// <inheritdoc cref="MinSamplingFactor"/>
    public const int MaxSamplingFactor = 4;

    /// <summary>块的边长（像素）。</summary>
    public const int BlockEdge = 8;

    /// <summary>
    /// 初始化一个分量。
    /// </summary>
    /// <param name="index">在帧里的序号（0 起）。</param>
    /// <param name="id">帧头里的分量标识符 Ci。</param>
    /// <param name="horizontalFactor">水平采样因子 Hi（已校验在 1-4）。</param>
    /// <param name="verticalFactor">垂直采样因子 Vi（已校验在 1-4）。</param>
    /// <param name="quantizationTableId">量化表编号 Tqi（已校验在 0-3）。</param>
    public JpegComponent(int index, int id, int horizontalFactor, int verticalFactor, int quantizationTableId)
    {
        Index = index;
        Id = id;
        HorizontalFactor = horizontalFactor;
        VerticalFactor = verticalFactor;
        QuantizationTableId = quantizationTableId;
    }

    /// <summary>在帧里的序号（0 起）。</summary>
    public int Index { get; }

    /// <summary>分量标识符 Ci（扫描头按它引用分量）。</summary>
    public int Id { get; }

    /// <summary>水平采样因子 Hi。</summary>
    public int HorizontalFactor { get; }

    /// <summary>垂直采样因子 Vi。</summary>
    public int VerticalFactor { get; }

    /// <summary>量化表编号 Tqi。</summary>
    public int QuantizationTableId { get; }

    /// <summary>分量自己的宽度（样本）：ceil(X × Hi / Hmax)（A.1.1）。</summary>
    public int Width { get; private set; }

    /// <summary>分量自己的高度（样本）：ceil(Y × Vi / Vmax)。</summary>
    public int Height { get; private set; }

    /// <summary>按 MCU 补齐之后每行的块数（交织扫描覆盖的范围，也是缓冲区的宽度）。</summary>
    public int BlocksPerLine { get; private set; }

    /// <summary>按 MCU 补齐之后的块行数。</summary>
    public int BlockRows { get; private set; }

    /// <summary>非交织扫描覆盖的每行块数：ceil(Width / 8)（A.2.2，不按 MCU 补齐）。</summary>
    public int ScanBlocksPerLine => (Width + BlockEdge - 1) / BlockEdge;

    /// <summary>非交织扫描覆盖的块行数：ceil(Height / 8)。</summary>
    public int ScanBlockRows => (Height + BlockEdge - 1) / BlockEdge;

    /// <summary>样本平面一行的字节数。</summary>
    public int PlaneStride => BlocksPerLine * BlockEdge;

    /// <summary>补齐之后的样本数（块数 × 64）。</summary>
    public long PaddedSamples => (long)BlocksPerLine * BlockRows * JpegZigZag.BlockSize;

    /// <summary>反量化、反 DCT 之后的样本平面（按 <see cref="PlaneStride"/> 排列）；分配之前为 null。</summary>
    public byte[]? Plane { get; set; }

    /// <summary>渐进模式下按块累积的量化系数（自然顺序，每块 64 个）；顺序模式不用。</summary>
    public short[]? Coefficients { get; set; }

    /// <summary>
    /// 这个分量第一次出现在扫描里时锁定的量化表（自然顺序）。
    /// </summary>
    /// <remarks>
    /// 量化表可以在两个扫描之间被重新定义；按 T.81 的语义，一个分量用的是它的第一个扫描开始时生效的那张表。
    /// </remarks>
    public ushort[]? QuantizationTable { get; set; }

    /// <summary>当前扫描选用的 DC 表。</summary>
    public JpegHuffmanTable? DcTable { get; set; }

    /// <summary>当前扫描选用的 AC 表。</summary>
    public JpegHuffmanTable? AcTable { get; set; }

    /// <summary>DC 预测值（上一个块的 DC），每个扫描与每个重启间隔开始时清零。</summary>
    public int DcPredictor { get; set; }

    /// <summary>顺序模式下这个分量是否已经被一个扫描解过（同一个分量的第二个顺序扫描被忽略）。</summary>
    public bool SequentialDone { get; set; }

    /// <summary>
    /// 渐进模式下每个系数位置已经解到的最低位（-1 表示还没有任何扫描覆盖它），用来校验扫描的先后关系（G.1.1.1.1）。
    /// </summary>
    public int[] CoefficientBits { get; } = CreateCoefficientBits();

    /// <summary>
    /// 按已校验的图片尺寸与帧的最大采样因子算出分量尺寸与块布局。
    /// </summary>
    /// <param name="imageWidth">图片宽度（已通过上限检查）。</param>
    /// <param name="imageHeight">图片高度。</param>
    /// <param name="maxHorizontal">帧里最大的水平采样因子。</param>
    /// <param name="maxVertical">帧里最大的垂直采样因子。</param>
    /// <param name="mcusPerLine">每行的 MCU 数。</param>
    /// <param name="mcuRows">MCU 行数。</param>
    public void ComputeLayout(int imageWidth, int imageHeight, int maxHorizontal, int maxVertical, int mcusPerLine, int mcuRows)
    {
        Width = (int)CeilDiv((long)imageWidth * HorizontalFactor, maxHorizontal);
        Height = (int)CeilDiv((long)imageHeight * VerticalFactor, maxVertical);
        BlocksPerLine = mcusPerLine * HorizontalFactor;
        BlockRows = mcuRows * VerticalFactor;
    }

    private static long CeilDiv(long value, long divisor) => (value + divisor - 1) / divisor;

    private static int[] CreateCoefficientBits()
    {
        var bits = new int[JpegZigZag.BlockSize];
        bits.AsSpan().Fill(-1);
        return bits;
    }
}
