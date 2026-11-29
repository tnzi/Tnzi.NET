namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 4×4 亮度子块的帧内预测模式（RFC 6386 第 11.2 节 intra_bmode），取值顺序就是规范的枚举顺序，
/// <see cref="Vp8Tables.SubblockModeProbabilities"/> 按这个顺序编下标。
/// </summary>
internal enum Vp8SubblockMode : byte
{
    /// <summary>上方与左侧像素的均值（B_DC_PRED）。</summary>
    DC = 0,

    /// <summary>TrueMotion：左 + 上 - 左上（B_TM_PRED）。</summary>
    TrueMotion = 1,

    /// <summary>按平滑后的上方像素逐列复制（B_VE_PRED）。</summary>
    Vertical = 2,

    /// <summary>按平滑后的左侧像素逐行复制（B_HE_PRED）。</summary>
    Horizontal = 3,

    /// <summary>向左下 45°（B_LD_PRED），用到右上方的四个像素。</summary>
    DownLeft = 4,

    /// <summary>向右下 45°（B_RD_PRED）。</summary>
    DownRight = 5,

    /// <summary>垂直偏右（B_VR_PRED）。</summary>
    VerticalRight = 6,

    /// <summary>垂直偏左（B_VL_PRED），用到右上方的像素。</summary>
    VerticalLeft = 7,

    /// <summary>水平偏下（B_HD_PRED）。</summary>
    HorizontalDown = 8,

    /// <summary>水平偏上（B_HU_PRED）。</summary>
    HorizontalUp = 9,
}
