namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 从第一分区逐个读出宏块头，并维护子块模式的上方 / 左侧上下文（RFC 6386 第 11 节）。
/// </summary>
/// <remarks>
/// 每次解码新建一个实例；上下文数组按已校验的宏块列数分配。
/// </remarks>
internal sealed class Vp8ModeReader
{
    /// <summary>B_PRED 与 16×16 模式之间那一位的概率（RFC 6386 第 11.2 节 kf_ymode_prob[0]）。</summary>
    private const int SubblockPredictedProbability = 145;

    /// <summary>16×16 模式树第二层的概率（kf_ymode_prob[1]）：区分 {DC, V} 与 {H, TM}。</summary>
    private const int LumaPairProbability = 156;

    /// <summary>kf_ymode_prob[2]：DC 与 V。</summary>
    private const int LumaDcOrVerticalProbability = 163;

    /// <summary>kf_ymode_prob[3]：H 与 TM。</summary>
    private const int LumaHorizontalOrTrueMotionProbability = 128;

    /// <summary>色度模式树的三个概率（RFC 6386 第 11.4 节 kf_uv_mode_prob）。</summary>
    private const int ChromaDcProbability = 142;

    /// <summary>kf_uv_mode_prob[1]：V 与 {H, TM}。</summary>
    private const int ChromaVerticalProbability = 114;

    /// <summary>kf_uv_mode_prob[2]：H 与 TM。</summary>
    private const int ChromaTrueMotionProbability = 183;

    /// <summary>每个宏块在一条边上的子块数。</summary>
    private const int SubblocksPerSide = 4;

    private readonly Vp8BoolDecoder _reader;
    private readonly Vp8SegmentHeader _segmentation;
    private readonly int? _skipProbability;
    private readonly Vp8SubblockMode[] _aboveModes;
    private readonly Vp8SubblockMode[] _leftModes = new Vp8SubblockMode[SubblocksPerSide];

    /// <summary>
    /// 新建读取器。
    /// </summary>
    /// <param name="reader">第一分区（已读过帧头）。</param>
    /// <param name="header">帧头。</param>
    /// <param name="macroblockColumns">宏块列数（已由尺寸校验得出）。</param>
    public Vp8ModeReader(Vp8BoolDecoder reader, Vp8FrameHeader header, int macroblockColumns)
    {
        Check.NotNull(reader);
        Check.NotNull(header);

        _reader = reader;
        _segmentation = header.Segmentation;
        _skipProbability = header.SkipProbability;

        // 帧的上边之外视为 B_DC_PRED（RFC 6386 第 11.3 节第 3 条），而它的值恰好是 0
        _aboveModes = new Vp8SubblockMode[macroblockColumns * SubblocksPerSide];
    }

    /// <summary>新的一行宏块开始：左侧上下文回到 B_DC_PRED。</summary>
    public void StartRow() => Array.Clear(_leftModes);

    /// <summary>
    /// 读出第 <paramref name="macroblockX"/> 列宏块的头。
    /// </summary>
    /// <param name="macroblockX">宏块列。</param>
    /// <param name="subblockModes">B_PRED 宏块的 16 个子块模式（光栅顺序）写到这里；其它宏块不写。</param>
    public Vp8MacroblockHeader Read(int macroblockX, Span<Vp8SubblockMode> subblockModes)
    {
        var segment = 0;
        if (_segmentation.UpdateMap)
        {
            var tree = _segmentation.TreeProbabilities;
            segment = !_reader.ReadBit(tree[0])
                ? (_reader.ReadBit(tree[1]) ? 1 : 0)
                : (_reader.ReadBit(tree[2]) ? 3 : 2);
        }

        var skip = _skipProbability is { } probability && _reader.ReadBit(probability);
        var above = _aboveModes.AsSpan(macroblockX * SubblocksPerSide, SubblocksPerSide);
        var subblockPredicted = !_reader.ReadBit(SubblockPredictedProbability);
        var lumaMode = Vp8MacroblockMode.DC;

        if (subblockPredicted)
        {
            ReadSubblockModes(above, subblockModes);
        }
        else
        {
            lumaMode = ReadLumaMode();

            // 16×16 宏块对后续子块模式的上下文贡献一个等价的子块模式（RFC 6386 第 11.3 节第 4 条）
            var equivalent = EquivalentSubblockMode(lumaMode);
            above.Fill(equivalent);
            _leftModes.AsSpan().Fill(equivalent);
        }

        var chromaMode = ReadChromaMode();
        return new Vp8MacroblockHeader(segment, skip, subblockPredicted, lumaMode, chromaMode);
    }

    private void ReadSubblockModes(Span<Vp8SubblockMode> above, Span<Vp8SubblockMode> modes)
    {
        var tree = Vp8Tables.SubblockModeTree;
        var allProbabilities = Vp8Tables.SubblockModeProbabilities;
        const int probabilitiesPerContext = Vp8Tables.SubblockModeCount - 1;

        for (var y = 0; y < SubblocksPerSide; y++)
        {
            for (var x = 0; x < SubblocksPerSide; x++)
            {
                var context = (((int)above[x] * Vp8Tables.SubblockModeCount) + (int)_leftModes[y]) * probabilitiesPerContext;
                var probabilities = allProbabilities.Slice(context, probabilitiesPerContext);

                // 树深不超过 9 层：每一步都走向更大的下标，叶子（非正数）结束
                var node = 0;
                do
                {
                    node = tree[node + (_reader.ReadBit(probabilities[node >> 1]) ? 1 : 0)];
                }
                while (node > 0);

                var mode = (Vp8SubblockMode)(-node);
                modes[(y * SubblocksPerSide) + x] = mode;
                above[x] = mode;
                _leftModes[y] = mode;
            }
        }
    }

    private Vp8MacroblockMode ReadLumaMode()
    {
        if (_reader.ReadBit(LumaPairProbability))
        {
            return _reader.ReadBit(LumaHorizontalOrTrueMotionProbability) ? Vp8MacroblockMode.TrueMotion : Vp8MacroblockMode.Horizontal;
        }

        return _reader.ReadBit(LumaDcOrVerticalProbability) ? Vp8MacroblockMode.Vertical : Vp8MacroblockMode.DC;
    }

    private Vp8MacroblockMode ReadChromaMode()
    {
        if (!_reader.ReadBit(ChromaDcProbability))
        {
            return Vp8MacroblockMode.DC;
        }

        if (!_reader.ReadBit(ChromaVerticalProbability))
        {
            return Vp8MacroblockMode.Vertical;
        }

        return _reader.ReadBit(ChromaTrueMotionProbability) ? Vp8MacroblockMode.TrueMotion : Vp8MacroblockMode.Horizontal;
    }

    private static Vp8SubblockMode EquivalentSubblockMode(Vp8MacroblockMode mode) => mode switch
    {
        Vp8MacroblockMode.Vertical => Vp8SubblockMode.Vertical,
        Vp8MacroblockMode.Horizontal => Vp8SubblockMode.Horizontal,
        Vp8MacroblockMode.TrueMotion => Vp8SubblockMode.TrueMotion,
        _ => Vp8SubblockMode.DC,
    };
}
