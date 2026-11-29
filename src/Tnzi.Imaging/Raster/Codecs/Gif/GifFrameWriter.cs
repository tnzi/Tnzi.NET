namespace Tnzi.Imaging.Raster.Codecs.Gif;

/// <summary>
/// 把 LZW 解出的一行行索引放到画布上：隔行顺序还原、按帧位置偏移、裁到画布之内、查颜色表。
/// </summary>
/// <remarks>
/// 画布已扩大到容纳整个帧，正常情况下没有像素落在画布之外；写入范围仍然在每一行都与画布宽高重新比较、
/// 越界的部分丢弃，这样即使调用方传进来的画布与帧不匹配，帧的位置字段也写不出画布。
/// </remarks>
internal sealed class GifFrameWriter
{
    private readonly Rgba32[] _canvas;
    private readonly int _canvasWidth;
    private readonly int _canvasHeight;
    private readonly GifImageDescriptor _frame;
    private readonly Rgba32[] _palette;

    /// <summary>
    /// 初始化。
    /// </summary>
    /// <param name="canvas">画布像素（全透明），按行排列。</param>
    /// <param name="canvasWidth">画布宽。</param>
    /// <param name="canvasHeight">画布高。</param>
    /// <param name="frame">帧描述。</param>
    /// <param name="palette">256 项的颜色表（表外的项不透明黑色，透明索引透明）。</param>
    public GifFrameWriter(Rgba32[] canvas, int canvasWidth, int canvasHeight, GifImageDescriptor frame, Rgba32[] palette)
    {
        _canvas = canvas;
        _canvasWidth = canvasWidth;
        _canvasHeight = canvasHeight;
        _frame = frame;
        _palette = palette;
    }

    /// <summary>
    /// 写一行。
    /// </summary>
    /// <param name="streamRow">这一行在数据流里的序号（隔行图里不是它在帧里的行号）。</param>
    /// <param name="indices">这一行的颜色索引；数据提前用完时可以比帧宽短。</param>
    public void WriteRow(int streamRow, ReadOnlySpan<byte> indices)
    {
        var y = _frame.Top + (_frame.Interlaced ? InterlacedRow(streamRow, _frame.Height) : streamRow);
        var visible = Math.Min(indices.Length, _canvasWidth - _frame.Left);
        if (y >= _canvasHeight || visible <= 0)
        {
            return;
        }

        var target = _canvas.AsSpan((y * _canvasWidth) + _frame.Left, visible);
        for (var i = 0; i < target.Length; i++)
        {
            target[i] = _palette[indices[i]];
        }
    }

    /// <summary>
    /// 隔行图里第 <paramref name="streamRow"/> 个传输的行是帧里的第几行（GIF89a 附录 E）：
    /// 第一遍每 8 行取第 0 行，第二遍每 8 行取第 4 行，第三遍每 4 行取第 2 行，第四遍取所有奇数行。
    /// </summary>
    private static int InterlacedRow(int streamRow, int height)
    {
        var pass1 = (height + 7) / 8;
        if (streamRow < pass1)
        {
            return streamRow * 8;
        }

        streamRow -= pass1;
        var pass2 = (height + 3) / 8;
        if (streamRow < pass2)
        {
            return 4 + (streamRow * 8);
        }

        streamRow -= pass2;
        var pass3 = (height + 1) / 4;
        return streamRow < pass3 ? 2 + (streamRow * 4) : 1 + ((streamRow - pass3) * 2);
    }
}
