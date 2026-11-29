namespace Tnzi.Imaging.Metadata;

/// <summary>
/// 缩放到目标尺寸时怎么对待宽高比。
/// </summary>
public enum ResizeMode
{
    /// <summary>
    /// 保持宽高比，整幅图放进目标框：结果的一边等于目标，另一边不超过目标（可能放大）。
    /// </summary>
    Max = 0,

    /// <summary>
    /// 拉伸到目标尺寸，不保持宽高比。
    /// </summary>
    Stretch = 1
}
