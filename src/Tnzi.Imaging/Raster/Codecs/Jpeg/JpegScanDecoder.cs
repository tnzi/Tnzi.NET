namespace Tnzi.Imaging.Raster.Codecs.Jpeg;

/// <summary>
/// 解一个扫描的熵编码数据（ITU-T T.81 F.2 顺序模式与 G.1.2 渐进模式的 Huffman 解码）。
/// </summary>
/// <remarks>
/// <para>
/// 顺序模式每解完一个块就反量化、反 DCT，直接写进分量的样本平面；渐进模式把系数累积在分量的系数缓冲区里，
/// 所有扫描结束之后再统一变换。
/// </para>
/// <para>
/// 数据不完整时不失败：一个重启间隔里数据提前结束（截断，或者半路出现了标记），或者遇到表里没有的码字，
/// 这个间隔剩下的块就保持原样（全 0 系数，即平坦的中灰），从下一个重启标记继续；没有重启间隔时整个扫描到此为止。
/// 这样每个扫描的工作量以「实际有数据的 MCU 数 + 重启间隔数 + 输入字节数」为界，不会在读不到数据的位置上空转。
/// </para>
/// <para>
/// 块的下标一律由已经校验过的帧布局算出，与码流里的任何计数无关：EOB 游程声明得再长，也只会让循环在最后一个块处正常结束。
/// </para>
/// </remarks>
internal static class JpegScanDecoder
{
    /// <summary>重启标记处理的结果。</summary>
    private enum RestartOutcome
    {
        /// <summary>找到了期望的重启标记，从它之后继续。</summary>
        Resumed,

        /// <summary>找到的是更靠后的重启标记：中间的间隔丢了，这个间隔没有数据。</summary>
        Missing,

        /// <summary>找到的不是重启标记（下一个段或 EOI），或者文件结束：这个扫描没有更多数据了。</summary>
        End,
    }

    /// <summary>
    /// 按 G.1.1.1.1 检查一个渐进扫描是否接在这个频带已有的扫描之后，并记下它覆盖到的位。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 每个分量、每个系数位置只能先有一次首次扫描（Ah = 0），之后每次细化一位、按位从高到低。
    /// 不符合的扫描（重复的、跳位的、AC 在 DC 之前的）被整个忽略：常见解码器对它们只给警告，
    /// 而照单全收意味着一个文件可以用成千上万个几字节的扫描头让同一批块被反复处理，工作量与输入大小脱钩。
    /// 有了这条约束，每个系数最多被 14 个扫描触及；但每个系数单独一个频带时，合法的扫描序列仍然可以让每个块被走上近千遍，
    /// 所以解码器另有一个按块计的总预算（见 <c>JpegDecoder.MaxBlockVisitsPerBlock</c>），超出的扫描同样整个跳过。
    /// </para>
    /// </remarks>
    /// <returns>扫描是否应当解码。</returns>
    public static bool AcceptProgression(JpegScan scan)
    {
        foreach (var component in scan.Components)
        {
            var bits = component.CoefficientBits;
            if (scan.SpectralStart > 0 && bits[0] < 0)
            {
                return false;
            }

            for (var k = scan.SpectralStart; k <= scan.SpectralEnd; k++)
            {
                var expected = scan.ApproximationHigh == 0 ? -1 : scan.ApproximationHigh;
                if (bits[k] != expected)
                {
                    return false;
                }
            }
        }

        foreach (var component in scan.Components)
        {
            component.CoefficientBits.AsSpan(scan.SpectralStart, scan.SpectralEnd - scan.SpectralStart + 1).Fill(scan.ApproximationLow);
        }

        return true;
    }

    /// <summary>
    /// 一个扫描要走过的块数：交织扫描是 MCU 数 × 每个 MCU 的块数，非交织扫描是分量自己的块数（不按 MCU 补齐）。
    /// </summary>
    public static long CountBlockVisits(JpegFrame frame, JpegScan scan)
    {
        if (!scan.IsInterleaved)
        {
            var component = scan.Components[0];
            return (long)component.ScanBlocksPerLine * component.ScanBlockRows;
        }

        long blocksPerMcu = 0;
        foreach (var component in scan.Components)
        {
            blocksPerMcu += component.HorizontalFactor * component.VerticalFactor;
        }

        return (long)frame.McusPerLine * frame.McuRows * blocksPerMcu;
    }

    /// <summary>
    /// 解码一个扫描。
    /// </summary>
    /// <param name="data">整份文件。</param>
    /// <param name="start">熵编码数据的起点（SOS 段之后）。</param>
    /// <param name="frame">帧（分量缓冲区已经分配）。</param>
    /// <param name="scan">扫描头。</param>
    /// <param name="restartInterval">重启间隔（MCU 数），0 表示没有。</param>
    /// <param name="cancellationToken">取消令牌，每个 MCU 行检查一次。</param>
    /// <returns>扫描之后下一个标记的位置（不是重启标记；没有时为文件长度）。</returns>
    public static int Decode(ReadOnlySpan<byte> data, int start, JpegFrame frame, JpegScan scan, int restartInterval, CancellationToken cancellationToken)
    {
        var reader = new JpegBitReader(data, start);
        Span<short> block = stackalloc short[JpegZigZag.BlockSize];

        var first = scan.Components[0];
        var mcusPerLine = scan.IsInterleaved ? frame.McusPerLine : first.ScanBlocksPerLine;
        var mcuRows = scan.IsInterleaved ? frame.McuRows : first.ScanBlockRows;
        var totalMcus = mcusPerLine * mcuRows;

        // 渐进 AC 首次扫描（非交织）里，EOB 游程覆盖的块什么都不用做，可以整段跳过而不必逐块走
        var skipEobRuns = frame.IsProgressive && scan.SpectralStart > 0 && scan.ApproximationHigh == 0;

        ResetPredictors(scan);
        var eobRun = 0;
        var damaged = false;
        var expectedRestart = 0;
        var mcu = 0;

        while (mcu < totalMcus)
        {
            if (mcu % mcusPerLine == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (restartInterval > 0 && mcu > 0 && mcu % restartInterval == 0)
            {
                var outcome = Resynchronize(data, ref reader, ref expectedRestart);
                if (outcome == RestartOutcome.End)
                {
                    break;
                }

                if (outcome == RestartOutcome.Missing)
                {
                    mcu += restartInterval;
                    continue;
                }

                ResetPredictors(scan);
                eobRun = 0;
                damaged = false;
            }

            if (damaged || reader.IsExhausted)
            {
                // 这一段的数据没了：剩下的块保持全 0 系数，跳到下一个重启间隔（没有重启间隔就结束扫描）
                if (restartInterval == 0)
                {
                    break;
                }

                mcu = ((mcu / restartInterval) + 1) * restartInterval;
                continue;
            }

            if (skipEobRuns && eobRun > 0)
            {
                // 跳到游程结束或下一个重启边界（重启时游程清零），先到者为准
                var boundary = restartInterval > 0 ? ((mcu / restartInterval) + 1) * restartInterval : totalMcus;
                var step = Math.Min(eobRun, Math.Min(boundary, totalMcus) - mcu);
                mcu += step;
                eobRun -= step;
                continue;
            }

            var mcuX = mcu % mcusPerLine;
            var mcuY = mcu / mcusPerLine;
            damaged = scan.IsInterleaved
                ? !DecodeInterleavedMcu(ref reader, frame, scan, mcuX, mcuY, block, ref eobRun)
                : !DecodeBlock(ref reader, frame, scan, first, mcuY, mcuX, block, ref eobRun);

            mcu++;
        }

        return FindNextSegment(data, reader.Position);
    }

    /// <summary>
    /// 在 <paramref name="position"/> 处或之后找下一个不是重启标记的标记（跳过熵编码数据里的 <c>FF 00</c>）。
    /// </summary>
    public static int FindNextSegment(ReadOnlySpan<byte> data, int position)
    {
        var at = FindMarker(data, position);
        while (at < data.Length && JpegMarker.IsRestart(data[at + 1]))
        {
            at = FindMarker(data, at + 2);
        }

        return at;
    }

    /// <summary>
    /// 在 <paramref name="position"/> 处或之后找下一个标记：<c>0xFF</c> 后跟既不是 0 也不是 0xFF 的字节。
    /// 返回那个 <c>0xFF</c> 的位置，找不到时返回文件长度。
    /// </summary>
    private static int FindMarker(ReadOnlySpan<byte> data, int position)
    {
        for (var at = Math.Max(position, 0); at + 1 < data.Length; at++)
        {
            if (data[at] == JpegMarker.Prefix && data[at + 1] != JpegMarker.Stuffing && data[at + 1] != JpegMarker.Prefix)
            {
                return at;
            }
        }

        return data.Length;
    }

    /// <summary>
    /// 在重启间隔的边界上找重启标记，按它的编号决定怎么继续。
    /// </summary>
    /// <remarks>
    /// 期望的编号按 RST0-RST7 循环。找到的正是期望的那个：越过它继续。找到的是之后一两个编号：
    /// 中间的数据丢了，这个间隔按没有数据处理，标记留给后面的边界。找到的是之前一两个编号：那是过时的标记，
    /// 越过它再找下一个。差得更远时无从判断，按期望的那个处理。不是重启标记：这个扫描结束了。
    /// 每一步要么让文件位置前进，要么让间隔计数前进，所以总步数以输入长度加间隔数为界。
    /// </remarks>
    private static RestartOutcome Resynchronize(ReadOnlySpan<byte> data, ref JpegBitReader reader, ref int expected)
    {
        var at = FindMarker(data, reader.Position);
        while (at < data.Length)
        {
            var marker = data[at + 1];
            if (!JpegMarker.IsRestart(marker))
            {
                reader.Restart(at);
                return RestartOutcome.End;
            }

            var distance = (marker - JpegMarker.Rst0 - expected) & (JpegMarker.RestartMarkerCount - 1);
            switch (distance)
            {
                case 0:
                case 3:
                case 4:
                case 5:
                    reader.Restart(at + 2);
                    expected = (expected + 1) & (JpegMarker.RestartMarkerCount - 1);
                    return RestartOutcome.Resumed;

                case 1:
                case 2:
                    reader.Restart(at);
                    expected = (expected + 1) & (JpegMarker.RestartMarkerCount - 1);
                    return RestartOutcome.Missing;

                default:
                    at = FindMarker(data, at + 2);
                    break;
            }
        }

        reader.Restart(data.Length);
        return RestartOutcome.End;
    }

    /// <summary>
    /// 交织扫描的一个 MCU：按扫描头的分量顺序，每个分量 Vi 行 × Hi 列个块（A.2.3）；数据损坏时返回 false。
    /// </summary>
    private static bool DecodeInterleavedMcu(ref JpegBitReader reader, JpegFrame frame, JpegScan scan, int mcuX, int mcuY, scoped Span<short> block, ref int eobRun)
    {
        foreach (var component in scan.Components)
        {
            for (var v = 0; v < component.VerticalFactor; v++)
            {
                for (var h = 0; h < component.HorizontalFactor; h++)
                {
                    var row = (mcuY * component.VerticalFactor) + v;
                    var column = (mcuX * component.HorizontalFactor) + h;
                    if (!DecodeBlock(ref reader, frame, scan, component, row, column, block, ref eobRun))
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    private static void ResetPredictors(JpegScan scan)
    {
        foreach (var component in scan.Components)
        {
            component.DcPredictor = 0;
        }
    }

    /// <summary>
    /// 解一个块；数据损坏（码字不在表里、系数位置越过 63）时返回 false。
    /// </summary>
    private static bool DecodeBlock(ref JpegBitReader reader, JpegFrame frame, JpegScan scan, JpegComponent component, int row, int column, scoped Span<short> block, ref int eobRun)
    {
        if (!frame.IsProgressive)
        {
            block.Clear();
            var ok = DecodeSequential(ref reader, component, block);
            var plane = component.Plane!;
            var stride = component.PlaneStride;
            var offset = (row * JpegComponent.BlockEdge * stride) + (column * JpegComponent.BlockEdge);
            JpegIdct.Transform(block, component.QuantizationTable!, plane.AsSpan(offset), stride);
            return ok;
        }

        var coefficients = component.Coefficients!.AsSpan(((row * component.BlocksPerLine) + column) * JpegZigZag.BlockSize, JpegZigZag.BlockSize);
        if (scan.SpectralStart == 0)
        {
            return scan.ApproximationHigh == 0
                ? DecodeDcFirst(ref reader, component, coefficients, scan.ApproximationLow)
                : DecodeDcRefine(ref reader, coefficients, scan.ApproximationLow);
        }

        return scan.ApproximationHigh == 0
            ? DecodeAcFirst(ref reader, component.AcTable!, coefficients, scan, ref eobRun)
            : DecodeAcRefine(ref reader, component.AcTable!, coefficients, scan, ref eobRun);
    }

    /// <summary>
    /// 顺序模式的一个块（F.2.2.1 DC 差值 + F.2.2.2 AC 游程）。
    /// </summary>
    private static bool DecodeSequential(ref JpegBitReader reader, JpegComponent component, scoped Span<short> block)
    {
        var size = component.DcTable!.Decode(ref reader);
        if (size < 0)
        {
            return false;
        }

        unchecked
        {
            component.DcPredictor += reader.ReceiveExtend(size);
            block[0] = (short)component.DcPredictor;
        }

        var ac = component.AcTable!;
        var natural = JpegZigZag.ToNatural;
        for (var k = 1; k <= JpegZigZag.LastIndex; k++)
        {
            var symbol = ac.Decode(ref reader);
            if (symbol < 0)
            {
                return false;
            }

            var run = symbol >> 4;
            size = symbol & 0x0F;
            if (size == 0)
            {
                if (run != ZeroRunLength)
                {
                    break; // EOB
                }

                k += ZeroRunLength; // ZRL：16 个 0（循环的 k++ 是第 16 个）
                continue;
            }

            k += run;
            if (k > JpegZigZag.LastIndex)
            {
                return false;
            }

            block[natural[k]] = (short)reader.ReceiveExtend(size);
        }

        return true;
    }

    /// <summary>AC 符号里表示「16 个 0」（ZRL）的游程值。</summary>
    private const int ZeroRunLength = 15;

    /// <summary>渐进模式 DC 首次扫描（G.1.2.1）：差值左移 Al 位。</summary>
    private static bool DecodeDcFirst(ref JpegBitReader reader, JpegComponent component, scoped Span<short> coefficients, int shift)
    {
        var size = component.DcTable!.Decode(ref reader);
        if (size < 0)
        {
            return false;
        }

        unchecked
        {
            component.DcPredictor += reader.ReceiveExtend(size);
            coefficients[0] = (short)(component.DcPredictor << shift);
        }

        return true;
    }

    /// <summary>渐进模式 DC 细化扫描：每个块一位，直接拼到第 Al 位上。</summary>
    private static bool DecodeDcRefine(ref JpegBitReader reader, scoped Span<short> coefficients, int shift)
    {
        if (reader.ReadBit() != 0)
        {
            coefficients[0] |= (short)(1 << shift);
        }

        return true;
    }

    /// <summary>
    /// 渐进模式 AC 首次扫描（G.1.2.2）：频带 Ss..Se 的游程编码，外加跨块的 EOB 游程。
    /// </summary>
    private static bool DecodeAcFirst(ref JpegBitReader reader, JpegHuffmanTable table, scoped Span<short> coefficients, JpegScan scan, ref int eobRun)
    {
        if (eobRun > 0)
        {
            eobRun--;
            return true;
        }

        var natural = JpegZigZag.ToNatural;
        var shift = scan.ApproximationLow;
        for (var k = scan.SpectralStart; k <= scan.SpectralEnd; k++)
        {
            var symbol = table.Decode(ref reader);
            if (symbol < 0)
            {
                return false;
            }

            var run = symbol >> 4;
            var size = symbol & 0x0F;
            if (size == 0)
            {
                if (run < ZeroRunLength)
                {
                    // EOBn：这个块与之后的 2^n + (n 位) - 1 个块在这个频带里都没有更多非零系数
                    eobRun = (1 << run) + reader.ReadBits(run) - 1;
                    break;
                }

                k += ZeroRunLength;
                continue;
            }

            k += run;
            if (k > scan.SpectralEnd)
            {
                return false;
            }

            coefficients[natural[k]] = unchecked((short)(reader.ReceiveExtend(size) * (1 << shift)));
        }

        return true;
    }

    /// <summary>
    /// 渐进模式 AC 细化扫描（G.1.2.3）：已有非零历史的系数每个读一位修正，新出现的非零系数只能是 ±2^Al。
    /// </summary>
    /// <remarks>
    /// 游程 R 数的是「没有非零历史的系数」，途经的有历史的系数各读一位修正位但不计入游程。
    /// EOB 游程覆盖的块仍要给它们已有的非零系数读修正位。
    /// </remarks>
    private static bool DecodeAcRefine(ref JpegBitReader reader, JpegHuffmanTable table, scoped Span<short> coefficients, JpegScan scan, ref int eobRun)
    {
        var natural = JpegZigZag.ToNatural;
        var positive = 1 << scan.ApproximationLow;
        var negative = -1 << scan.ApproximationLow;
        var end = scan.SpectralEnd;
        var k = scan.SpectralStart;

        if (eobRun == 0)
        {
            for (; k <= end; k++)
            {
                var symbol = table.Decode(ref reader);
                if (symbol < 0)
                {
                    return false;
                }

                var run = symbol >> 4;
                var size = symbol & 0x0F;
                var value = 0;
                if (size != 0)
                {
                    // 新的非零系数：大小只能是 1 位，再读一位符号（大小写成别的值时照样只读一位，与常见解码器一致）
                    value = reader.ReadBit() != 0 ? positive : negative;
                }
                else if (run != ZeroRunLength)
                {
                    eobRun = (1 << run) + reader.ReadBits(run);
                    break;
                }

                // 越过 run 个零历史系数（ZRL 时是 16 个），新系数落在其后的第一个零历史位置上
                k = SkipZeroHistory(ref reader, coefficients, k, end, run, positive, negative);
                if (k <= end && value != 0)
                {
                    coefficients[natural[k]] = (short)value;
                }
            }
        }

        if (eobRun > 0)
        {
            for (; k <= end; k++)
            {
                ref var coefficient = ref coefficients[natural[k]];
                if (coefficient != 0)
                {
                    Refine(ref reader, ref coefficient, positive, negative);
                }
            }

            eobRun--;
        }

        return true;
    }

    /// <summary>
    /// 从 <paramref name="k"/> 起越过 <paramref name="run"/> 个零历史系数，途经的非零历史系数各读一位修正位；
    /// 返回第 run + 1 个零历史系数的位置（频带里没有那么多时返回 end + 1）。
    /// </summary>
    private static int SkipZeroHistory(ref JpegBitReader reader, scoped Span<short> coefficients, int k, int end, int run, int positive, int negative)
    {
        var natural = JpegZigZag.ToNatural;
        for (; k <= end; k++)
        {
            ref var coefficient = ref coefficients[natural[k]];
            if (coefficient != 0)
            {
                Refine(ref reader, ref coefficient, positive, negative);
            }
            else if (run == 0)
            {
                return k;
            }
            else
            {
                run--;
            }
        }

        return k;
    }

    /// <summary>修正位为 1 且这一位还没有置上时，按系数的符号把幅值加上 2^Al。</summary>
    private static void Refine(ref JpegBitReader reader, ref short coefficient, int positive, int negative)
    {
        if (reader.ReadBit() != 0 && (coefficient & positive) == 0)
        {
            coefficient = unchecked((short)(coefficient + (coefficient >= 0 ? positive : negative)));
        }
    }
}
