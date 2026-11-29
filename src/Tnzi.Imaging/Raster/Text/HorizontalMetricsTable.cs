namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// hmtx 表：每个字形的前进宽度（OpenType 规范「hmtx - Horizontal Metrics Table」）。
/// </summary>
/// <remarks>
/// 前 numberOfHMetrics 个字形各有一条 4 字节记录（advanceWidth、lsb）；其后的字形共用最后一条记录的前进宽度
/// （等宽字体与中日韩字体常这样压缩）。左侧距用不到：TrueType 字形的坐标本身就是相对笔位原点的。
/// 表比声明的短时，只用表里真有的记录，其余字形同样按最后一条的宽度处理。
/// </remarks>
internal sealed class HorizontalMetricsTable
{
    private const int LongMetricSize = 4;

    private readonly FontTableReader _table;
    private readonly int _metricCount;

    private HorizontalMetricsTable(FontTableReader table, int metricCount)
    {
        _table = table;
        _metricCount = metricCount;
    }

    /// <summary>
    /// 建立度量表。
    /// </summary>
    /// <param name="table">hmtx 表。</param>
    /// <param name="numberOfHMetrics">hhea 声明的完整记录数。</param>
    /// <param name="glyphCount">字形数。</param>
    /// <exception cref="FontFormatException">一条完整记录都没有。</exception>
    public static HorizontalMetricsTable Create(FontTableReader table, int numberOfHMetrics, int glyphCount)
    {
        // 声明的条数不得多于字形数（规范要求），也不得多于表里放得下的条数。
        var metricCount = Math.Min(Math.Min(numberOfHMetrics, glyphCount), table.Length / LongMetricSize);
        if (metricCount < 1)
        {
            throw new FontFormatException($"The 'hmtx' table has no usable metrics (numberOfHMetrics {numberOfHMetrics}, {table.Length} bytes).");
        }

        return new HorizontalMetricsTable(table, metricCount);
    }

    /// <summary>
    /// 一个字形的前进宽度（字体单位）。
    /// </summary>
    /// <param name="glyph">字形编号，调用方保证不小于 0。</param>
    public int GetAdvanceWidth(int glyph)
    {
        var index = Math.Min(glyph, _metricCount - 1);
        return _table.ReadUInt16((long)index * LongMetricSize);
    }
}
