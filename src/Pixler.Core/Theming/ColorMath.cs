using System.Globalization;

namespace Pixler.Core.Theming;

public readonly record struct RgbaColor(byte R, byte G, byte B, byte A = 255)
{
    public static RgbaColor FromHex(string hex)
    {
        var value = (hex ?? string.Empty).Trim().TrimStart('#');
        if (value.Length == 8)
        {
            // #AARRGGBB
            return new RgbaColor(
                byte.Parse(value[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                byte.Parse(value[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                byte.Parse(value[6..8], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                byte.Parse(value[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }

        if (value.Length == 6)
        {
            return new RgbaColor(
                byte.Parse(value[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                byte.Parse(value[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                byte.Parse(value[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }

        return new RgbaColor(124, 108, 255);
    }

    public string ToHex(bool includeAlpha = false) => includeAlpha
        ? $"#{A:X2}{R:X2}{G:X2}{B:X2}"
        : $"#{R:X2}{G:X2}{B:X2}";

    public static RgbaColor Lerp(RgbaColor a, RgbaColor b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return new RgbaColor(
            (byte)Math.Round(a.R + ((b.R - a.R) * t)),
            (byte)Math.Round(a.G + ((b.G - a.G) * t)),
            (byte)Math.Round(a.B + ((b.B - a.B) * t)),
            (byte)Math.Round(a.A + ((b.A - a.A) * t)));
    }

    public RgbaColor WithAlpha(byte alpha) => new(R, G, B, alpha);

    public double RelativeLuminance()
    {
        static double Channel(byte value)
        {
            var s = value / 255d;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(R)) + (0.7152 * Channel(G)) + (0.0722 * Channel(B));
    }

    public double ContrastWith(RgbaColor other)
    {
        var a = RelativeLuminance();
        var b = other.RelativeLuminance();
        var lighter = Math.Max(a, b);
        var darker = Math.Min(a, b);
        return (lighter + 0.05) / (darker + 0.05);
    }

    public RgbaColor ToHsl(out double h, out double s, out double l)
    {
        var r = R / 255d;
        var g = G / 255d;
        var b = B / 255d;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;
        l = (max + min) / 2;
        if (delta < 0.00001)
        {
            h = 0;
            s = 0;
            return this;
        }

        s = l > 0.5 ? delta / (2 - max - min) : delta / (max + min);
        if (max == r)
        {
            h = ((g - b) / delta + (g < b ? 6 : 0)) / 6;
        }
        else if (max == g)
        {
            h = ((b - r) / delta + 2) / 6;
        }
        else
        {
            h = ((r - g) / delta + 4) / 6;
        }

        return this;
    }

    public static RgbaColor FromHsl(double h, double s, double l, byte alpha = 255)
    {
        h = ((h % 1) + 1) % 1;
        s = Math.Clamp(s, 0, 1);
        l = Math.Clamp(l, 0, 1);
        double r, g, b;
        if (s == 0)
        {
            r = g = b = l;
        }
        else
        {
            var q = l < 0.5 ? l * (1 + s) : l + s - (l * s);
            var p = (2 * l) - q;
            r = HueToRgb(p, q, h + (1d / 3));
            g = HueToRgb(p, q, h);
            b = HueToRgb(p, q, h - (1d / 3));
        }

        return new RgbaColor((byte)Math.Round(r * 255), (byte)Math.Round(g * 255), (byte)Math.Round(b * 255), alpha);

        static double HueToRgb(double p, double q, double t)
        {
            if (t < 0) { t += 1; }
            if (t > 1) { t -= 1; }
            if (t < 1d / 6) { return p + ((q - p) * 6 * t); }
            if (t < 1d / 2) { return q; }
            if (t < 2d / 3) { return p + ((q - p) * ((2d / 3) - t) * 6); }
            return p;
        }
    }

    public RgbaColor AdjustLightness(double delta)
    {
        ToHsl(out var h, out var s, out var l);
        return FromHsl(h, s, l + delta, A);
    }

    public RgbaColor WithSaturation(double saturation)
    {
        ToHsl(out var h, out _, out var l);
        return FromHsl(h, saturation, l, A);
    }
}

public static class ColorMath
{
    public static RgbaColor AccentForTheme(string hex, bool lightTheme)
    {
        var color = RgbaColor.FromHex(hex);
        color.ToHsl(out var h, out var s, out var l);
        var clamped = RgbaColor.FromHsl(
            h,
            Math.Clamp(s, 0.48, 0.86),
            lightTheme ? Math.Clamp(l, 0.34, 0.52) : Math.Clamp(l, 0.58, 0.74));
        return clamped;
    }

    public static RgbaColor BestTextOn(RgbaColor background)
    {
        var white = new RgbaColor(255, 255, 255);
        var black = new RgbaColor(16, 17, 24);
        return white.ContrastWith(background) >= black.ContrastWith(background) ? white : black;
    }

    public static AccentSet Derive(RgbaColor accent, bool lightTheme)
    {
        var hover = lightTheme ? accent.AdjustLightness(-0.06) : accent.AdjustLightness(0.06);
        var pressed = lightTheme ? accent.AdjustLightness(-0.12) : accent.AdjustLightness(-0.10);
        var soft = accent.WithAlpha(lightTheme ? (byte)42 : (byte)46);
        var glow = accent.WithAlpha(80);
        return new AccentSet(accent, hover, pressed, soft, glow, BestTextOn(accent));
    }
}

public sealed record AccentSet(RgbaColor Accent, RgbaColor Hover, RgbaColor Pressed, RgbaColor Soft, RgbaColor Glow, RgbaColor TextOnAccent);
