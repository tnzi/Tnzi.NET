namespace Tnzi.Imaging.Tests;

/// <summary>font-reference.json 的根：提交进仓库的子集与本机字体。</summary>
internal sealed record FontReferenceFile(FontReference Subset, FontReference[] Installed);
