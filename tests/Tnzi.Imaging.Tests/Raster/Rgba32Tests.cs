namespace Tnzi.Imaging.Tests;

/// <summary>
/// 像素 / 颜色类型。
/// </summary>
public class Rgba32Tests
{
    [Theory]
    [InlineData("#FF8000", 255, 128, 0, 255)]
    [InlineData("ff800080", 255, 128, 0, 128)]
    [InlineData("#f80", 255, 136, 0, 255)]
    [InlineData("#f808", 255, 136, 0, 136)]
    [InlineData("  #000000  ", 0, 0, 0, 255)]
    public void TryParseHex_AcceptsTheFourShapes(string hex, byte r, byte g, byte b, byte a)
    {
        Rgba32.TryParseHex(hex, out var color).ShouldBeTrue();
        color.ShouldBe(new Rgba32(r, g, b, a));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#")]
    [InlineData("#12")]
    [InlineData("#12345")]
    [InlineData("#GGGGGG")]
    [InlineData("#123456789")]
    public void TryParseHex_RejectsEverythingElse(string? hex)
    {
        Rgba32.TryParseHex(hex, out var color).ShouldBeFalse();
        color.ShouldBe(Rgba32.Transparent);
    }

    [Fact]
    public void ToHex_RoundTrips()
    {
        var color = new Rgba32(1, 2, 254, 7);
        Rgba32.TryParseHex(color.ToHex(), out var parsed).ShouldBeTrue();
        parsed.ShouldBe(color);
    }

    [Theory]
    [InlineData(0.5f, 128)]
    [InlineData(-1f, 0)]
    [InlineData(2f, 255)]
    [InlineData(float.NaN, 0)]
    public void WithAlpha_ClampsAndKeepsTheColour(float alpha, byte expected)
    {
        var color = new Rgba32(10, 20, 30).WithAlpha(alpha);
        color.ShouldBe(new Rgba32(10, 20, 30, expected));
    }

    [Fact]
    public void Default_IsTransparentBlack_AndTheLayoutIsFourBytes()
    {
        default(Rgba32).ShouldBe(new Rgba32(0, 0, 0, 0));
        Marshal.SizeOf<Rgba32>().ShouldBe(4);
    }
}
