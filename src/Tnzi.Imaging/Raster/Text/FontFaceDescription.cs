namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// 扫描一个字面得到的描述：名称与风格，足够把它归进家族、按风格挑选，而不需要载入轮廓。
/// </summary>
/// <param name="FamilyName">家族名：排版家族名（name ID 16）优先，没有时取家族名（ID 1）。</param>
/// <param name="LegacyFamilyName">家族名（ID 1）；与 <paramref name="FamilyName"/> 不同时也能按它查到这个字面。</param>
/// <param name="StyleName">风格名（ID 17 优先，其次 ID 2），仅供诊断。</param>
/// <param name="Weight">字重（OS/2 usWeightClass；粗体但没有 OS/2 时按 700）。</param>
/// <param name="WidthClass">宽度等级（OS/2 usWidthClass，5 为正常）。</param>
/// <param name="IsBold">是否粗体：字重 &gt;= 600，或 OS/2 fsSelection / head macStyle 的粗体位。</param>
/// <param name="IsItalic">是否斜体或倾斜。</param>
/// <param name="FaceOffset">字面表目录在文件里的偏移。</param>
internal sealed record FontFaceDescription(
    string FamilyName,
    string LegacyFamilyName,
    string? StyleName,
    int Weight,
    int WidthClass,
    bool IsBold,
    bool IsItalic,
    long FaceOffset)
{
    /// <summary>算作粗体的最小字重（usWeightClass 600 = Semi-bold）。</summary>
    public const int BoldWeightThreshold = 600;

    /// <summary>粗体的标准字重。</summary>
    public const int BoldWeight = 700;
}
