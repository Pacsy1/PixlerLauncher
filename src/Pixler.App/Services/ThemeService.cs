using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Pixler.Core.Config;
using Pixler.Core.Theming;

namespace Pixler.App.Services;

public interface IThemeService
{
    string CurrentTheme { get; }
    bool IsLight { get; }
    AccentSet CurrentAccent { get; }

    void Apply(string themeName, string accentMode, string fixedAccent, string? instanceAccent, string? artPreset);
}

public sealed class ThemeService : IThemeService
{
    private ThemePalette _palette = ThemePalette.Midnight;

    public string CurrentTheme => _palette.Name;
    public bool IsLight => _palette.IsLight;
    public AccentSet CurrentAccent { get; private set; } = ColorMath.Derive(RgbaColor.FromHex("#7C6CFF"), false);

    public void Apply(string themeName, string accentMode, string fixedAccent, string? instanceAccent, string? artPreset)
    {
        var palette = ThemePalette.For(themeName);
        _palette = palette;

        var accentHex = accentMode switch
        {
            "off" => palette.Accent,
            "fixed" => fixedAccent,
            _ => string.IsNullOrWhiteSpace(instanceAccent) ? palette.Accent : instanceAccent!,
        };

        if (palette.Name == "Mono")
        {
            accentHex = palette.Accent;
        }

        var accent = ColorMath.AccentForTheme(accentHex, palette.IsLight);
        var accentSet = ColorMath.Derive(accent, palette.IsLight);
        CurrentAccent = accentSet;

        var (top, mid, glow) = Ambient(palette, accentSet, artPreset, accentMode);
        ApplyPalette(palette, accentSet, top, mid, glow);

        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = palette.IsLight ? ThemeVariant.Light : ThemeVariant.Dark;
        }
    }

    private static (RgbaColor Top, RgbaColor Mid, RgbaColor Glow) Ambient(
        ThemePalette palette,
        AccentSet accent,
        string? artPreset,
        string accentMode)
    {
        var baseColor = RgbaColor.FromHex(palette.Base);
        if (palette.Name == "Mono" || accentMode == "off")
        {
            return (
                RgbaColor.FromHex(palette.BackdropTop),
                RgbaColor.FromHex(palette.BackdropMid),
                accent.Accent);
        }

        var preset = ArtPreset.Get(artPreset);
        var artTop = RgbaColor.FromHex(preset.Top);
        var artMid = RgbaColor.FromHex(preset.Mid);
        var artGlow = RgbaColor.FromHex(preset.Glow);

        if (palette.Name is "Aurora" or "Ember")
        {
            artTop = RgbaColor.Lerp(RgbaColor.FromHex(palette.BackdropTop), artTop, 0.55);
            artMid = RgbaColor.Lerp(RgbaColor.FromHex(palette.BackdropMid), artMid, 0.5);
        }

        if (palette.IsLight)
        {
            artTop = RgbaColor.Lerp(artTop, new RgbaColor(255, 255, 255), 0.66);
            artMid = RgbaColor.Lerp(artMid, new RgbaColor(255, 255, 255), 0.8);
            artGlow = RgbaColor.Lerp(artGlow, accent.Accent, 0.5);
        }
        else
        {
            artTop = RgbaColor.Lerp(baseColor, artTop, 0.85);
            artMid = RgbaColor.Lerp(baseColor, artMid, 0.75);
            artGlow = RgbaColor.Lerp(artGlow, accent.Accent, 0.35);
        }

        return (artTop, artMid, artGlow);
    }

    private static void ApplyPalette(ThemePalette p, AccentSet accent, RgbaColor top, RgbaColor mid, RgbaColor glow)
    {
        var resources = Application.Current?.Resources;
        if (resources is null)
        {
            return;
        }

        void Pair(string name, RgbaColor color)
        {
            resources[name + "Color"] = ToColor(color);
            resources[name + "Brush"] = new SolidColorBrush(ToColor(color));
        }

        Pair("Base", RgbaColor.FromHex(p.Base));
        Pair("Surface1", RgbaColor.FromHex(p.Surface1));
        Pair("Surface2", RgbaColor.FromHex(p.Surface2));
        Pair("Surface3", RgbaColor.FromHex(p.Surface3));
        Pair("SurfaceSolid", RgbaColor.FromHex(p.SurfaceSolid));
        Pair("Stroke", RgbaColor.FromHex(p.Stroke));
        Pair("StrokeTop", RgbaColor.FromHex(p.StrokeTop));
        Pair("StrokeStrong", RgbaColor.FromHex(p.StrokeStrong));
        Pair("TextPrimary", RgbaColor.FromHex(p.TextPrimary));
        Pair("TextSecondary", RgbaColor.FromHex(p.TextSecondary));
        Pair("TextTertiary", RgbaColor.FromHex(p.TextTertiary));

        Pair("Accent", accent.Accent);
        Pair("AccentHover", accent.Hover);
        Pair("AccentPressed", accent.Pressed);
        Pair("AccentSoft", accent.Soft);
        Pair("AccentGlow", accent.Glow);
        Pair("TextOnAccent", accent.TextOnAccent);

        Pair("Success", RgbaColor.FromHex("#3DD6A0"));
        Pair("Warning", RgbaColor.FromHex("#FFB454"));
        Pair("Danger", RgbaColor.FromHex("#FF6B7A"));
        Pair("Info", RgbaColor.FromHex("#5AB0FF"));

        Pair("BackdropTop", top);
        Pair("BackdropMid", mid);
        Pair("BackdropBottom", RgbaColor.FromHex(p.Base));
        Pair("BackdropGlow", glow);
        Pair("BackdropGlow2", RgbaColor.FromHex(p.Name == "Mono" ? p.BackdropMid : "#5A7C6CFF"));

        Pair("HeroBadge", p.IsLight ? new RgbaColor(255, 255, 255, 110) : new RgbaColor(255, 255, 255, 32));
        Pair("HeroDim", p.IsLight ? new RgbaColor(242, 243, 248, 190) : new RgbaColor(13, 15, 22, 170));
        Pair("Scrim", p.IsLight ? new RgbaColor(18, 20, 28, 90) : new RgbaColor(3, 4, 8, 170));
        Pair("Divider", RgbaColor.FromHex(p.Stroke));

        // Semantic aliases
        Pair("AppBackground", RgbaColor.FromHex(p.Base));
        Pair("PanelBackground", RgbaColor.FromHex(p.Surface1));
        Pair("RaisedBackground", RgbaColor.FromHex(p.Surface2));
        Pair("BorderSubtle", RgbaColor.FromHex(p.Stroke));
        Pair("BorderStrong", RgbaColor.FromHex(p.StrokeStrong));
        Pair("Focus", accent.Accent);
        Pair("SelectionBg", accent.Soft);
        Pair("TextOnDanger", new RgbaColor(255, 255, 255));

        // Legacy keys kept so older resources and styles keep compiling.
        Pair("Deepslate", RgbaColor.FromHex(p.Base));
        Pair("Tuff", RgbaColor.FromHex(p.SurfaceSolid));
        Pair("Cobble", RgbaColor.FromHex(p.Surface2));
        Pair("Bone", RgbaColor.FromHex(p.TextPrimary));
        Pair("Ash", RgbaColor.FromHex(p.TextSecondary));
        Pair("Amethyst", accent.Accent);
        Pair("Glowstone", accent.Accent);
        Pair("TextOnGlowstone", accent.TextOnAccent);
        Pair("BevelLight", RgbaColor.FromHex(p.StrokeTop));
        Pair("BevelDark", new RgbaColor(0, 0, 0, 60));
        Pair("StatusBar", new RgbaColor(255, 255, 255, 10));
    }

    private static Avalonia.Media.Color ToColor(RgbaColor color) => Avalonia.Media.Color.FromArgb(color.A, color.R, color.G, color.B);
}

public sealed record ThemePalette(
    string Name,
    bool IsLight,
    string Base,
    string Surface1,
    string Surface2,
    string Surface3,
    string SurfaceSolid,
    string Stroke,
    string StrokeTop,
    string StrokeStrong,
    string TextPrimary,
    string TextSecondary,
    string TextTertiary,
    string Accent,
    string BackdropTop,
    string BackdropMid)
{
    public static readonly ThemePalette Midnight = new(
        "Midnight", false,
        Base: "#0D0F16",
        Surface1: "#0FFFFFFF",
        Surface2: "#17FFFFFF",
        Surface3: "#24FFFFFF",
        SurfaceSolid: "#1A1D28",
        Stroke: "#1AFFFFFF",
        StrokeTop: "#29FFFFFF",
        StrokeStrong: "#33FFFFFF",
        TextPrimary: "#F4F5FA",
        TextSecondary: "#A3FFFFFF",
        TextTertiary: "#6BFFFFFF",
        Accent: "#7C6CFF",
        BackdropTop: "#2A2348",
        BackdropMid: "#1A1D30");

    public static readonly ThemePalette Cloud = new(
        "Cloud", true,
        Base: "#F2F3F8",
        Surface1: "#0D0B1020",
        Surface2: "#160B1020",
        Surface3: "#240B1020",
        SurfaceSolid: "#FFFFFF",
        Stroke: "#1A0B1020",
        StrokeTop: "#2E0B1020",
        StrokeStrong: "#330B1020",
        TextPrimary: "#12141C",
        TextSecondary: "#A30B1020",
        TextTertiary: "#6B0B1020",
        Accent: "#5B4BE0",
        BackdropTop: "#E6E9F5",
        BackdropMid: "#F2F3F8");

    public static readonly ThemePalette Aurora = new(
        "Aurora", false,
        Base: "#071514",
        Surface1: "#0FFFFFFF",
        Surface2: "#16FFFFFF",
        Surface3: "#24FFFFFF",
        SurfaceSolid: "#0F2422",
        Stroke: "#1AFFFFFF",
        StrokeTop: "#2AFFFFFF",
        StrokeStrong: "#33FFFFFF",
        TextPrimary: "#EAFBF7",
        TextSecondary: "#A8FFFFFF",
        TextTertiary: "#6EFFFFFF",
        Accent: "#2FD6C0",
        BackdropTop: "#0E3A35",
        BackdropMid: "#0A1F1D");

    public static readonly ThemePalette Ember = new(
        "Ember", false,
        Base: "#160E0C",
        Surface1: "#0FFFFFFF",
        Surface2: "#16FFFFFF",
        Surface3: "#24FFFFFF",
        SurfaceSolid: "#2A1A16",
        Stroke: "#1AFFFFFF",
        StrokeTop: "#2AFFFFFF",
        StrokeStrong: "#33FFFFFF",
        TextPrimary: "#FFF3ED",
        TextSecondary: "#A8FFFFFF",
        TextTertiary: "#6EFFFFFF",
        Accent: "#FF8A5B",
        BackdropTop: "#3A1B17",
        BackdropMid: "#1D1110");

    public static readonly ThemePalette Mono = new(
        "Mono", false,
        Base: "#101113",
        Surface1: "#0FFFFFFF",
        Surface2: "#17FFFFFF",
        Surface3: "#24FFFFFF",
        SurfaceSolid: "#1B1D22",
        Stroke: "#1AFFFFFF",
        StrokeTop: "#29FFFFFF",
        StrokeStrong: "#33FFFFFF",
        TextPrimary: "#F2F3F5",
        TextSecondary: "#A3FFFFFF",
        TextTertiary: "#6BFFFFFF",
        Accent: "#C7CBD5",
        BackdropTop: "#1B1D22",
        BackdropMid: "#101113");

    public static ThemePalette For(string? name) => name switch
    {
        "Cloud" => Cloud,
        "Aurora" => Aurora,
        "Ember" => Ember,
        "Mono" => Mono,
        _ => Midnight,
    };
}
