namespace Tnzi.Imaging.Raster;

/// <summary>
/// 字体的字重风格：常规或粗体。
/// </summary>
/// <remarks>
/// 只区分这两档，因为框架画文字（验证码、水印）只用到这两档；斜体与更细的字重不在需求里。
/// 粗体取的是字体家族里真实的粗体字面，不做合成加粗。
/// </remarks>
public enum FontStyle
{
    /// <summary>常规。</summary>
    Regular,

    /// <summary>粗体。</summary>
    Bold
}
