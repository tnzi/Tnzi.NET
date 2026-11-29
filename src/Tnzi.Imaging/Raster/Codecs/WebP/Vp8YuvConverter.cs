namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 把解出的 YUV 4:2:0 平面转成 RGBA：色度用双线性的「fancy」上采样，颜色用 BT.601 的 14 位定点换算。
/// </summary>
/// <remarks>
/// <para>
/// VP8 规范只定义到 YUV 为止，YUV 到 RGB 怎么做由解码器决定。这里刻意与 libwebp 默认解码的输出逐位一致
/// （浏览器、ImageMagick、Pillow 都用它），这样同一张 WebP 在这里与在别处解出的像素相同：
/// </para>
/// <list type="bullet">
/// <item>上采样：每个输出像素的色度是最近的 4 个色度采样按 9:3:3:1 加权；
/// 按 libwebp 的整数步骤先算 (s + 3h + 3v + d + 8) >> 3，再与最近采样 s 取平均。
/// 画面边缘缺的采样用最近的那一个代替（等价于边缘只在一个方向上做 3:1 插值）。
/// 只使用画面范围内的色度采样，宏块网格补出来的那部分不参与。</item>
/// <item>颜色：Y、U、V 各乘一个 14 位定点系数后取高位（乘积右移 8 位），相加后右移 6 位并裁到 0-255。</item>
/// </list>
/// <para>alpha 一律为 255；带 ALPH 块的图由容器解码器再叠上 alpha。</para>
/// </remarks>
internal static class Vp8YuvConverter
{
    /// <summary>Y 的系数：1.164（(255 / 219) × 2^14，取整）。</summary>
    private const int LumaFactor = 19077;

    /// <summary>V 对 R 的系数：1.596 × 2^14。</summary>
    private const int VToRed = 26149;

    /// <summary>U 对 G 的系数：0.391 × 2^14。</summary>
    private const int UToGreen = 6419;

    /// <summary>V 对 G 的系数：0.813 × 2^14。</summary>
    private const int VToGreen = 13320;

    /// <summary>U 对 B 的系数：2.018 × 2^14。</summary>
    private const int UToBlue = 33050;

    /// <summary>R 的偏移：抵掉 Y 的 16 与 V 的 128，并带上最后右移 6 位的舍入。</summary>
    private const int RedOffset = -14234;

    /// <summary>G 的偏移。</summary>
    private const int GreenOffset = 8708;

    /// <summary>B 的偏移。</summary>
    private const int BlueOffset = -17685;

    /// <summary>相加之后的定点小数位数。</summary>
    private const int FractionBits = 6;

    /// <summary>每转换这么多行检查一次取消。</summary>
    private const int RowsPerCancellationCheck = 16;

    /// <summary>
    /// 把平面里左上角 <paramref name="width"/> × <paramref name="height"/> 的画面转成 RGBA 像素。
    /// </summary>
    /// <param name="planes">已经过环路滤波的平面。</param>
    /// <param name="width">画面宽度（不超过平面宽度）。</param>
    /// <param name="height">画面高度（不超过平面高度）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public static Rgba32[] ToRgba(Vp8Planes planes, int width, int height, CancellationToken cancellationToken)
    {
        Check.NotNull(planes);
        Check.InRange(width, 1, planes.LumaStride);
        Check.InRange(height, 1, planes.Y.Length / planes.LumaStride);

        var pixels = GC.AllocateUninitializedArray<Rgba32>(width * height);
        var chromaWidth = (width + 1) / 2;
        var chromaHeight = (height + 1) / 2;
        var uRow = new byte[width];
        var vRow = new byte[width];

        for (var y = 0; y < height; y++)
        {
            if (y % RowsPerCancellationCheck == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            // 第 y 行离哪一行色度最近、另一侧是哪一行：奇数行在 (y - 1) / 2 与 (y + 1) / 2 之间偏上，偶数行偏下
            int near;
            int far;
            if ((y & 1) == 1)
            {
                near = y >> 1;
                far = near + 1;
            }
            else
            {
                near = y >> 1;
                far = near - 1;
            }

            far = Math.Clamp(far, 0, chromaHeight - 1);
            UpsampleRow(planes.U, planes.ChromaStride, near, far, chromaWidth, uRow);
            UpsampleRow(planes.V, planes.ChromaStride, near, far, chromaWidth, vRow);

            var luma = planes.Y.AsSpan(y * planes.LumaStride, width);
            var output = pixels.AsSpan(y * width, width);
            for (var x = 0; x < width; x++)
            {
                output[x] = ToRgb(luma[x], uRow[x], vRow[x]);
            }
        }

        return pixels;
    }

    /// <summary>
    /// 一行输出像素的色度：每个像素取最近的色度采样 s、水平邻居 h、竖直邻居 v 与对角 d 做 9:3:3:1 插值。
    /// </summary>
    /// <remarks>
    /// 输出第 2k - 1 与 2k 列夹在色度第 k - 1 与 k 列之间，分别靠近前者与后者；第 0 列与（宽度为偶数时的）最后一列
    /// 只有一个最近的色度列，水平邻居就取它自己。
    /// </remarks>
    private static void UpsampleRow(byte[] plane, int stride, int nearRow, int farRow, int chromaWidth, Span<byte> destination)
    {
        var near = plane.AsSpan(nearRow * stride, chromaWidth);
        var far = plane.AsSpan(farRow * stride, chromaWidth);
        var last = chromaWidth - 1;

        destination[0] = Interpolate(near[0], near[0], far[0], far[0]);
        for (var k = 1; k <= last; k++)
        {
            int leftNear = near[k - 1], rightNear = near[k], leftFar = far[k - 1], rightFar = far[k];
            destination[(2 * k) - 1] = Interpolate(leftNear, rightNear, leftFar, rightFar);
            destination[2 * k] = Interpolate(rightNear, leftNear, rightFar, leftFar);
        }

        if ((destination.Length & 1) == 0)
        {
            destination[^1] = Interpolate(near[last], near[last], far[last], far[last]);
        }
    }

    /// <summary>
    /// 9:3:3:1 插值，按 libwebp 的整数步骤：先 (s + 3h + 3v + d + 8) >> 3，再与 s 取平均（向下取整）。
    /// </summary>
    private static byte Interpolate(int s, int h, int v, int d) => (byte)((((s + (3 * h) + (3 * v) + d + 8) >> 3) + s) >> 1);

    private static Rgba32 ToRgb(int y, int u, int v)
    {
        var luma = MultiplyHigh(y, LumaFactor);
        var r = ToChannel(luma + MultiplyHigh(v, VToRed) + RedOffset);
        var g = ToChannel(luma - MultiplyHigh(u, UToGreen) - MultiplyHigh(v, VToGreen) + GreenOffset);
        var b = ToChannel(luma + MultiplyHigh(u, UToBlue) + BlueOffset);
        return new Rgba32(r, g, b, 255);
    }

    private static int MultiplyHigh(int value, int factor) => (value * factor) >> 8;

    private static byte ToChannel(int value)
    {
        var shifted = value >> FractionBits;
        return (uint)shifted <= byte.MaxValue ? (byte)shifted : shifted < 0 ? (byte)0 : byte.MaxValue;
    }
}
