using Pixler.Core.Theming;

namespace Pixler.Tests;

public class ColorMathTests
{
    [Fact]
    public void FromHexParsesSixDigitHex()
    {
        var color = RgbaColor.FromHex("#7C6CFF");

        Assert.Equal((byte)0x7C, color.R);
        Assert.Equal((byte)0x6C, color.G);
        Assert.Equal((byte)0xFF, color.B);
        Assert.Equal((byte)255, color.A);
    }

    [Fact]
    public void FromHexParsesFourDigitHexAsAlphaQualified()
    {
        var color = RgbaColor.FromHex("#80FF0000");

        Assert.Equal((byte)0x80, color.A);
        Assert.Equal((byte)0xFF, color.R);
        Assert.Equal((byte)0x00, color.G);
        Assert.Equal((byte)0x00, color.B);
    }

    [Fact]
    public void FromHexFallsBackOnGarbage()
    {
        var color = RgbaColor.FromHex("not-a-color");

        Assert.Equal((byte)0x7C, color.R);
        Assert.Equal((byte)0x6C, color.G);
        Assert.Equal((byte)0xFF, color.B);
    }

    [Fact]
    public void ToHexRoundsTrip()
    {
        Assert.Equal("#7C6CFF", RgbaColor.FromHex("#7C6CFF").ToHex());
        Assert.Equal("#7C6CFF80", RgbaColor.FromHex("#7C6CFF80").ToHex(includeAlpha: true));
    }

    [Fact]
    public void ContrastWithReturnsAtLeastFourPointFiveForReadableTextPairs()
    {
        var text = RgbaColor.FromHex("#F4F5FA");
        var background = RgbaColor.FromHex("#0D0F16");

        Assert.True(text.ContrastWith(background) >= 4.5);
    }
}
