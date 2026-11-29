namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 解一个 VP8 关键帧：切分区、逐宏块读模式与残差、预测并重建、环路滤波，最后转成 RGBA。
/// </summary>
/// <remarks>
/// <para>
/// 每次解码新建一个实例（持有这一帧的全部状态），用完即弃；<see cref="Vp8Decoder"/> 的静态入口因此无状态、可并发调用。
/// 构造时尺寸已经过 <see cref="ImageDecodeOptions.EnsureWithinLimit"/>，之后的每一块缓冲区都由宏块行列数推出。
/// </para>
/// <para>
/// 帧内预测用的是<b>未经环路滤波</b>的重建像素（与 libwebp 相同）。这里的做法是：每解完一行宏块，
/// 才对它的上一行做滤波。上一行的滤波只改动上一行与再上一行的像素，所以正在重建的这一行
/// 读到的上方与左侧像素都还是未滤波的；滤波本身仍按光栅顺序进行，结果与整帧解完再按序滤波相同。
/// </para>
/// <para>
/// 截断与损坏：每个宏块之后检查第一分区与它所在的 DCT 分区有没有读过末尾，读过就整帧拒绝
/// （libwebp 对同一份数据也拒绝），所以「补进来的零」永远不会变成输出，工作量也不会超出数据所能支撑的宏块数太多。
/// </para>
/// </remarks>
internal sealed class Vp8FrameDecoder
{
    /// <summary>亮度工作区的行距。一行容纳左侧 1 列、本块 16 列与右上方 4 列，留出余量。</summary>
    private const int LumaWorkStride = 32;

    /// <summary>亮度工作区里本块左上角的位置：上方留一行，左侧留 8 列。</summary>
    private const int LumaWorkOrigin = LumaWorkStride + 8;

    /// <summary>亮度工作区大小：上方一行 + 16 行。</summary>
    private const int LumaWorkSize = LumaWorkStride * 17;

    /// <summary>色度工作区的行距。</summary>
    private const int ChromaWorkStride = 16;

    /// <summary>色度工作区里本块左上角的位置。</summary>
    private const int ChromaWorkOrigin = ChromaWorkStride + 4;

    /// <summary>色度工作区大小：上方一行 + 8 行。</summary>
    private const int ChromaWorkSize = ChromaWorkStride * 9;

    /// <summary>帧上边之外的像素值（RFC 6386 第 12.2 节）。</summary>
    private const byte AboveEdgeValue = 127;

    /// <summary>帧左边之外的像素值（RFC 6386 第 12.2 节）。</summary>
    private const byte LeftEdgeValue = 129;

    /// <summary>每个 DCT 分区大小在分区表里占 3 字节（RFC 6386 第 9.5 节）。</summary>
    private const int PartitionSizeBytes = 3;

    private readonly Vp8FrameTag _tag;
    private readonly Vp8FrameHeader _header;
    private readonly Vp8BoolDecoder _firstPartition;
    private readonly Vp8BoolDecoder[] _tokenPartitions;
    private readonly int _columns;
    private readonly int _rows;
    private readonly Vp8Planes _planes;
    private readonly Vp8ModeReader _modes;
    private readonly Vp8ResidualReader _residuals;
    private readonly Vp8DequantFactors[] _dequantization;
    private readonly Vp8FilterStrength[] _filterStrengths;
    private readonly byte[] _workY = new byte[LumaWorkSize];
    private readonly byte[] _workU = new byte[ChromaWorkSize];
    private readonly byte[] _workV = new byte[ChromaWorkSize];
    private readonly short[] _coefficients = new short[Vp8ResidualReader.CoefficientCount];
    private readonly Vp8BlockContent[] _content = new Vp8BlockContent[Vp8ResidualReader.BlockCount];
    private readonly Vp8SubblockMode[] _subblockModes = new Vp8SubblockMode[16];
    private Vp8FilterStrength[] _rowStrengths;
    private bool[] _rowInner;
    private Vp8FilterStrength[] _previousRowStrengths;
    private bool[] _previousRowInner;

    /// <summary>
    /// 读帧头、切分区并分配这一帧的缓冲区。
    /// </summary>
    /// <param name="data">VP8 数据（从帧标记开始），解码期间不得修改。</param>
    /// <param name="tag">已校验的帧标记；它的尺寸已经通过像素上限检查。</param>
    /// <exception cref="InvalidImageContentException">帧头截断，或分区表与数据长度不符。</exception>
    public Vp8FrameDecoder(byte[] data, Vp8FrameTag tag)
    {
        Check.NotNull(data);

        _tag = tag;
        _firstPartition = new Vp8BoolDecoder(data, Vp8FrameTag.Size, tag.FirstPartitionSize);
        _header = Vp8FrameHeader.Read(_firstPartition);
        if (_firstPartition.IsPastEnd)
        {
            throw new InvalidImageContentException("The VP8 first partition ends inside the frame header.");
        }

        _tokenPartitions = SplitTokenPartitions(data, Vp8FrameTag.Size + tag.FirstPartitionSize, _header.PartitionCount);

        _columns = (tag.Width + 15) >> 4;
        _rows = (tag.Height + 15) >> 4;
        _planes = new Vp8Planes(_columns, _rows);
        _modes = new Vp8ModeReader(_firstPartition, _header, _columns);
        _residuals = new Vp8ResidualReader(_header.CoefficientProbabilities, _columns);
        _dequantization = Vp8DequantFactors.ForSegments(_header.Segmentation, _header.Quantizers);
        _filterStrengths = Vp8FilterStrength.ForSegments(_header.Segmentation, _header.Filter);
        _rowStrengths = new Vp8FilterStrength[_columns];
        _rowInner = new bool[_columns];
        _previousRowStrengths = new Vp8FilterStrength[_columns];
        _previousRowInner = new bool[_columns];
    }

    /// <summary>环路滤波是否开启：帧级强度为 0 时整帧不滤（不论各段怎么设，与 libwebp 一致）。</summary>
    private bool FilterEnabled => _header.Filter.Level != 0;

    /// <summary>
    /// 解出整帧并裁成画面尺寸。
    /// </summary>
    /// <param name="cancellationToken">取消令牌，每行宏块检查一次。</param>
    /// <exception cref="InvalidImageContentException">宏块数据截断。</exception>
    public RasterImage Decode(CancellationToken cancellationToken)
    {
        var partitionMask = _tokenPartitions.Length - 1;
        for (var mbY = 0; mbY < _rows; mbY++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _modes.StartRow();
            _residuals.StartRow();

            // 第 y 行宏块的系数在第 (y mod 分区数) 个 DCT 分区里（RFC 6386 第 9.5 节）
            var tokens = _tokenPartitions[mbY & partitionMask];
            for (var mbX = 0; mbX < _columns; mbX++)
            {
                DecodeMacroblock(tokens, mbX, mbY);
            }

            if (FilterEnabled && mbY > 0)
            {
                FilterRow(mbY - 1, _previousRowStrengths, _previousRowInner);
            }

            (_rowStrengths, _previousRowStrengths) = (_previousRowStrengths, _rowStrengths);
            (_rowInner, _previousRowInner) = (_previousRowInner, _rowInner);
        }

        if (FilterEnabled)
        {
            FilterRow(_rows - 1, _previousRowStrengths, _previousRowInner);
        }

        var pixels = Vp8YuvConverter.ToRgba(_planes, _tag.Width, _tag.Height, cancellationToken);
        return new RasterImage(_tag.Width, _tag.Height, pixels);
    }

    /// <summary>
    /// 切出 DCT 分区（RFC 6386 第 9.5 节）：第一分区之后是 (分区数 - 1) 个 3 字节的分区大小，再依次是各分区，最后一个分区占到数据末尾。
    /// </summary>
    /// <remarks>
    /// 分区表与每个分区大小都是文件声明的数，逐个对照剩余长度校验：表本身超出数据、某个分区越过末尾、
    /// 或者最后一个分区为空（libwebp 同样拒绝），都按损坏处理。中间的分区可以为空，
    /// 它只有在真的被某一行宏块用到时才会因为「读过末尾」被拒绝。
    /// </remarks>
    private static Vp8BoolDecoder[] SplitTokenPartitions(byte[] data, int start, int count)
    {
        var tableLength = PartitionSizeBytes * (count - 1);
        if (data.Length - start < tableLength)
        {
            throw new InvalidImageContentException($"The VP8 table of {count} partition sizes runs past the end of the data.");
        }

        var partitions = new Vp8BoolDecoder[count];
        var offset = start + tableLength;
        for (var p = 0; p < count - 1; p++)
        {
            var entry = start + (p * PartitionSizeBytes);
            var size = data[entry] | (data[entry + 1] << 8) | (data[entry + 2] << 16);
            if (size > data.Length - offset)
            {
                throw new InvalidImageContentException($"VP8 partition {p + 1} declares {size} bytes but only {data.Length - offset} remain.");
            }

            partitions[p] = new Vp8BoolDecoder(data, offset, size);
            offset += size;
        }

        var lastSize = data.Length - offset;
        if (lastSize == 0)
        {
            throw new InvalidImageContentException("The last VP8 partition is empty.");
        }

        partitions[count - 1] = new Vp8BoolDecoder(data, offset, lastSize);
        return partitions;
    }

    private void DecodeMacroblock(Vp8BoolDecoder tokens, int mbX, int mbY)
    {
        var header = _modes.Read(mbX, _subblockModes);
        var hasCoefficients = false;
        if (header.SkipsCoefficients)
        {
            _residuals.Skip(mbX, header.IsSubblockPredicted, _content);
        }
        else
        {
            hasCoefficients = _residuals.Read(tokens, mbX, header.IsSubblockPredicted, _dequantization[header.Segment], _coefficients, _content);
        }

        if (_firstPartition.IsPastEnd || tokens.IsPastEnd)
        {
            throw new InvalidImageContentException($"The VP8 data ends inside macroblock ({mbX}, {mbY}).");
        }

        ReconstructLuma(header, mbX, mbY);
        ReconstructChroma(header.ChromaMode, mbX, mbY);

        // 内部子块边缘只在 B_PRED 宏块或者确实有残差的宏块上滤（RFC 6386 第 15 节）
        _rowStrengths[mbX] = _filterStrengths[(header.Segment * 2) + (header.IsSubblockPredicted ? 1 : 0)];
        _rowInner[mbX] = header.IsSubblockPredicted || hasCoefficients;
    }

    private void ReconstructLuma(Vp8MacroblockHeader header, int mbX, int mbY)
    {
        var work = _workY.AsSpan();
        FillLumaBorders(work, mbX, mbY);
        var coefficients = _coefficients.AsSpan();

        if (header.IsSubblockPredicted)
        {
            // 右边一列子块的「右上方」一律取上方宏块行的那 4 个像素（RFC 6386 第 12.3 节），
            // 对第 1-3 行子块来说，它们就放在这几行的第 16-19 列
            var aboveRight = work.Slice(LumaWorkOrigin - LumaWorkStride + 16, 4);
            for (var row = 3; row < 15; row += 4)
            {
                aboveRight.CopyTo(work.Slice(LumaWorkOrigin + (row * LumaWorkStride) + 16, 4));
            }

            for (var n = 0; n < 16; n++)
            {
                var offset = LumaWorkOrigin + ((n >> 2) * 4 * LumaWorkStride) + ((n & 3) * 4);
                Vp8Predictor.PredictSubblock(_subblockModes[n], work, offset, LumaWorkStride);
                Vp8Transform.AddResidual(_content[n], coefficients.Slice(n * 16, 16), work, offset, LumaWorkStride);
            }
        }
        else
        {
            Vp8Predictor.PredictBlock(header.LumaMode, 16, work, LumaWorkOrigin, LumaWorkStride, mbY > 0, mbX > 0);
            for (var n = 0; n < 16; n++)
            {
                var offset = LumaWorkOrigin + ((n >> 2) * 4 * LumaWorkStride) + ((n & 3) * 4);
                Vp8Transform.AddResidual(_content[n], coefficients.Slice(n * 16, 16), work, offset, LumaWorkStride);
            }
        }

        var stride = _planes.LumaStride;
        var target = (mbY * 16 * stride) + (mbX * 16);
        for (var y = 0; y < 16; y++)
        {
            work.Slice(LumaWorkOrigin + (y * LumaWorkStride), 16).CopyTo(_planes.Y.AsSpan(target + (y * stride), 16));
        }
    }

    private void ReconstructChroma(Vp8MacroblockMode mode, int mbX, int mbY)
    {
        ReconstructChromaPlane(mode, _workU, _planes.U, Vp8ResidualReader.UOffset, 16, mbX, mbY);
        ReconstructChromaPlane(mode, _workV, _planes.V, Vp8ResidualReader.VOffset, 20, mbX, mbY);
    }

    private void ReconstructChromaPlane(Vp8MacroblockMode mode, byte[] workBuffer, byte[] plane, int coefficientOffset, int firstBlock, int mbX, int mbY)
    {
        var work = workBuffer.AsSpan();
        var stride = _planes.ChromaStride;
        var origin = (mbY * 8 * stride) + (mbX * 8);
        FillBorders(work, ChromaWorkOrigin, ChromaWorkStride, 8, plane, origin, stride, mbX, mbY);

        Vp8Predictor.PredictBlock(mode, 8, work, ChromaWorkOrigin, ChromaWorkStride, mbY > 0, mbX > 0);
        var coefficients = _coefficients.AsSpan(coefficientOffset, 4 * Vp8ResidualReader.CoefficientsPerBlock);
        for (var n = 0; n < 4; n++)
        {
            var offset = ChromaWorkOrigin + ((n >> 1) * 4 * ChromaWorkStride) + ((n & 1) * 4);
            Vp8Transform.AddResidual(_content[firstBlock + n], coefficients.Slice(n * 16, 16), work, offset, ChromaWorkStride);
        }

        for (var y = 0; y < 8; y++)
        {
            work.Slice(ChromaWorkOrigin + (y * ChromaWorkStride), 8).CopyTo(plane.AsSpan(origin + (y * stride), 8));
        }
    }

    /// <summary>
    /// 亮度工作区的边框：上方一行、左上角、左侧一列，外加右上方的 4 个像素。
    /// </summary>
    /// <remarks>
    /// 最右一列宏块没有右上方的宏块，右上方 4 个像素取上方一行的最后一个像素（与 libwebp 一致）；
    /// 第一行宏块的整个上方（含右上方与左上角）都是 127。
    /// </remarks>
    private void FillLumaBorders(Span<byte> work, int mbX, int mbY)
    {
        var stride = _planes.LumaStride;
        var origin = (mbY * 16 * stride) + (mbX * 16);
        FillBorders(work, LumaWorkOrigin, LumaWorkStride, 16, _planes.Y, origin, stride, mbX, mbY);

        var aboveRight = work.Slice(LumaWorkOrigin - LumaWorkStride + 16, 4);
        if (mbY == 0)
        {
            aboveRight.Fill(AboveEdgeValue);
        }
        else if (mbX < _columns - 1)
        {
            _planes.Y.AsSpan(origin - stride + 16, 4).CopyTo(aboveRight);
        }
        else
        {
            aboveRight.Fill(_planes.Y[origin - stride + 15]);
        }
    }

    /// <summary>
    /// 从平面里取出块的上方一行、左侧一列与左上角放进工作区；帧边缘之外按规范填 127（上）与 129（左）。
    /// </summary>
    /// <remarks>
    /// 左上角：第一行宏块取 127；其余行里第一列宏块取 129（它在左边缘之外），别的取平面里的实际像素。
    /// 平面里这些像素此时都还没有经过环路滤波（见类说明）。
    /// </remarks>
    private static void FillBorders(Span<byte> work, int workOrigin, int workStride, int size, byte[] plane, int planeOrigin, int planeStride, int mbX, int mbY)
    {
        var above = work.Slice(workOrigin - workStride, size);
        if (mbY == 0)
        {
            above.Fill(AboveEdgeValue);
            work[workOrigin - workStride - 1] = AboveEdgeValue;
        }
        else
        {
            plane.AsSpan(planeOrigin - planeStride, size).CopyTo(above);
            work[workOrigin - workStride - 1] = mbX > 0 ? plane[planeOrigin - planeStride - 1] : LeftEdgeValue;
        }

        for (var y = 0; y < size; y++)
        {
            work[workOrigin + (y * workStride) - 1] = mbX > 0 ? plane[planeOrigin + (y * planeStride) - 1] : LeftEdgeValue;
        }
    }

    private void FilterRow(int mbY, Vp8FilterStrength[] strengths, bool[] inner)
    {
        var simple = _header.Filter.Simple;
        for (var mbX = 0; mbX < _columns; mbX++)
        {
            Vp8LoopFilter.FilterMacroblock(simple, strengths[mbX], inner[mbX], _planes, mbX, mbY);
        }
    }
}
