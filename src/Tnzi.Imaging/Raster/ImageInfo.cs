namespace Tnzi.Imaging.Raster;

/// <summary>
/// 只读文件头得到的图片信息：格式与（方向校正之后的）尺寸。
/// </summary>
/// <param name="Format">格式。</param>
/// <param name="Width">宽度（像素）。</param>
/// <param name="Height">高度（像素）。</param>
[ExperimentalApi(Reason = "The in-house raster engine is new; its surface may still grow and change as formats and operations are added")]
public sealed record ImageInfo(ImageFormatInfo Format, int Width, int Height)
{
    /// <summary>像素总数。</summary>
    public long Pixels => (long)Width * Height;
}
