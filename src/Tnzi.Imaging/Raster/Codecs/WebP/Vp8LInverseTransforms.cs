namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// VP8L 四种变换的逆变换（RFC 9649 第 3.5 节）。
/// </summary>
/// <remarks>
/// 子图下标一律由变换宽度与块位数算出：子图本身就是按 <see cref="Vp8LDecoder.DivideRoundUp"/> 的尺寸解出来的，
/// 所以 <c>(y &gt;&gt; bits) × 子图宽 + (x &gt;&gt; bits)</c> 恒在子图之内。
/// </remarks>
internal static class Vp8LInverseTransforms
{
    /// <summary>调色板固定 256 项：超出实际大小的下标按规范映射为透明黑（第 3.5.4 节）。</summary>
    public const int PaletteSize = 256;

    /// <summary>
    /// 调色板大小 → 像素打包位数（RFC 9649 第 3.5.4 节 Table 3）。
    /// </summary>
    public static int PackingBits(int tableSize) => tableSize switch
    {
        <= 2 => 3,
        <= 4 => 2,
        <= 16 => 1,
        _ => 0,
    };

    /// <summary>
    /// 把解出的差分调色板还原成 256 项的调色板（逐通道累加，第 3.5.4 节）。
    /// </summary>
    /// <param name="deltas">解出的调色板子图（1..256 项）。</param>
    public static uint[] BuildPalette(uint[] deltas)
    {
        var palette = new uint[PaletteSize];
        var previous = 0u;
        for (var i = 0; i < deltas.Length; i++)
        {
            previous = Vp8LPixel.Add(deltas[i], previous);
            palette[i] = previous;
        }

        return palette;
    }

    /// <summary>
    /// 施加一个逆变换，返回结果（颜色索引会放宽图像，返回新数组；其余就地修改并返回原数组）。
    /// </summary>
    /// <param name="transform">变换。</param>
    /// <param name="pixels">输入像素；颜色索引的输入宽度是打包后的宽度，其余与 <see cref="Vp8LTransform.Width"/> 相同。</param>
    /// <param name="height">图像高度。</param>
    /// <param name="cancellationToken">取消令牌，按行检查。</param>
    public static uint[] Apply(Vp8LTransform transform, uint[] pixels, int height, CancellationToken cancellationToken)
    {
        switch (transform.Type)
        {
            case Vp8LTransformType.Predictor:
                InversePredictor(transform, pixels, height, cancellationToken);
                return pixels;

            case Vp8LTransformType.Color:
                InverseColor(transform, pixels, height, cancellationToken);
                return pixels;

            case Vp8LTransformType.SubtractGreen:
                AddGreen(pixels);
                return pixels;

            default:
                return InverseColorIndexing(transform, pixels, height, cancellationToken);
        }
    }

    private static void InversePredictor(Vp8LTransform transform, uint[] pixels, int height, CancellationToken cancellationToken)
    {
        var width = transform.Width;
        var bits = transform.Bits;
        var modesWidth = Vp8LDecoder.DivideRoundUp(width, bits);

        for (var y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = y * width;
            var modesRow = (y >> bits) * modesWidth;
            for (var x = 0; x < width; x++)
            {
                var mode = (int)((transform.Data[modesRow + (x >> bits)] >> 8) & 0xF);
                var index = row + x;
                pixels[index] = Vp8LPixel.Add(pixels[index], Vp8LPredictor.Predict(mode, pixels, index, x, width));
            }
        }
    }

    private static void InverseColor(Vp8LTransform transform, uint[] pixels, int height, CancellationToken cancellationToken)
    {
        var width = transform.Width;
        var bits = transform.Bits;
        var elementsWidth = Vp8LDecoder.DivideRoundUp(width, bits);

        for (var y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = y * width;
            var elementsRow = (y >> bits) * elementsWidth;
            for (var x = 0; x < width; x++)
            {
                // 变换元素以像素存放：红 = red_to_blue，绿 = green_to_blue，蓝 = green_to_red（第 3.5.2 节）
                var element = transform.Data[elementsRow + (x >> bits)];
                var greenToRed = (sbyte)element;
                var greenToBlue = (sbyte)(element >> 8);
                var redToBlue = (sbyte)(element >> 16);

                var argb = pixels[row + x];
                var green = (sbyte)(argb >> 8);
                var red = (int)((argb >> 16) & 0xFF) + ColorTransformDelta(greenToRed, green);
                var blue = (int)(argb & 0xFF) + ColorTransformDelta(greenToBlue, green) + ColorTransformDelta(redToBlue, (sbyte)red);
                pixels[row + x] = (argb & 0xFF00FF00u) | ((uint)(red & 0xFF) << 16) | (uint)(blue & 0xFF);
            }
        }
    }

    /// <summary>3.5 定点数乘一个有符号通道值（第 3.5.2 节 ColorTransformDelta）。</summary>
    private static int ColorTransformDelta(sbyte transform, sbyte color) => (transform * color) >> 5;

    private static void AddGreen(uint[] pixels)
    {
        for (var i = 0; i < pixels.Length; i++)
        {
            var argb = pixels[i];
            var green = (argb >> 8) & 0xFF;
            var redBlue = ((argb & 0x00FF00FFu) + ((green << 16) | green)) & 0x00FF00FFu;
            pixels[i] = (argb & 0xFF00FF00u) | redBlue;
        }
    }

    private static uint[] InverseColorIndexing(Vp8LTransform transform, uint[] packed, int height, CancellationToken cancellationToken)
    {
        var width = transform.Width;
        var bits = transform.Bits;
        var palette = transform.Data;

        if (bits == 0)
        {
            for (var i = 0; i < packed.Length; i++)
            {
                packed[i] = palette[(packed[i] >> 8) & 0xFF];
            }

            return packed;
        }

        // 打包：每个绿色字节里放 2^bits 个下标，低位是最左的像素（第 3.5.4 节）
        var packedWidth = Vp8LDecoder.DivideRoundUp(width, bits);
        var pixelsPerByte = 1 << bits;
        var bitsPerPixel = 8 >> bits;
        var indexMask = (1u << bitsPerPixel) - 1;
        var output = new uint[(long)width * height];

        for (var y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = y * packedWidth;
            var destination = y * width;
            for (var x = 0; x < width; x++)
            {
                var green = (packed[source + (x >> bits)] >> 8) & 0xFF;
                var index = (green >> ((x & (pixelsPerByte - 1)) * bitsPerPixel)) & indexMask;
                output[destination + x] = palette[index];
            }
        }

        return output;
    }
}
