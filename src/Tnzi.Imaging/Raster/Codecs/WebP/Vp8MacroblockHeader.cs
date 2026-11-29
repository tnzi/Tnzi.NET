namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 一个宏块在第一分区里的头部：段号、跳过标志与预测模式（RFC 6386 第 19.3 节 macroblock_header，关键帧部分）。
/// </summary>
/// <param name="Segment">段号 0-3。</param>
/// <param name="SkipsCoefficients">编码器声明这个宏块没有非零系数（只在帧头启用了这个标志时可能为真）。</param>
/// <param name="IsSubblockPredicted">亮度是否按 16 个 4×4 子块各自预测（B_PRED）；子块模式另行给出。</param>
/// <param name="LumaMode">16×16 亮度模式（<paramref name="IsSubblockPredicted"/> 为假时有效）。</param>
/// <param name="ChromaMode">8×8 色度模式。</param>
internal readonly record struct Vp8MacroblockHeader(int Segment, bool SkipsCoefficients, bool IsSubblockPredicted, Vp8MacroblockMode LumaMode, Vp8MacroblockMode ChromaMode);
