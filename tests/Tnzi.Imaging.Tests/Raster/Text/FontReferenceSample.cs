namespace Tnzi.Imaging.Tests;

/// <summary>一个字符的参考数据：字形编号、前进宽度、轮廓（点按 x、y、是否在曲线上平铺）。</summary>
internal sealed record FontReferenceSample(int CodePoint, int Glyph, int Advance, int[] ContourEnds, float[] Points);
