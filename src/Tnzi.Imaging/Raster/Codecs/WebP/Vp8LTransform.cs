namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 读到的一个变换及其参数。
/// </summary>
/// <param name="Type">变换类型。</param>
/// <param name="Width">变换输出的图像宽度（读到它时的宽度；颜色索引之后的变换看到的是打包后的窄宽度）。</param>
/// <param name="Bits">预测 / 颜色变换的块大小位数，或颜色索引的打包位数（0..3）。</param>
/// <param name="Data">预测 / 颜色变换的子图，或颜色索引的 256 项调色板（未用到的项为透明黑）；减绿为空。</param>
internal sealed record Vp8LTransform(Vp8LTransformType Type, int Width, int Bits, uint[] Data);
