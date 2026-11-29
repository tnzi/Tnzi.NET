namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// 表目录里的一条记录：表标签、表在文件里的偏移与长度（已验证落在文件之内）。
/// </summary>
/// <param name="Tag">表标签（见 <see cref="TableTags"/>）。</param>
/// <param name="Offset">从文件开头算的偏移（.ttc 里也是从整个文件开头算）。</param>
/// <param name="Length">表长度。</param>
internal readonly record struct TableRecord(uint Tag, long Offset, int Length);
