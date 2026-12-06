using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Pixler.Core.Instances;
using Pixler.Core.Theming;

namespace Pixler.App.ViewModels;

public partial class InstanceViewModel : ObservableObject
{
    private LinearGradientBrush _artBrush;
    private RadialGradientBrush _glowBrush;

    public InstanceViewModel(MinecraftInstance model)
    {
        Model = model;
        _artBrush = BuildArtBrush(model);
        _glowBrush = BuildGlowBrush(model);
    }

    public MinecraftInstance Model { get; private set; }

    public string Id => Model.Id;
    public string Name => Model.Name;
    public string MinecraftVersion => Model.MinecraftVersion;
    public string Loader => string.IsNullOrWhiteSpace(Model.Loader) ? "Vanilla" : Model.Loader;
    public string LoaderVersion => Model.LoaderVersion ?? "";
    public string VersionLine => string.IsNullOrWhiteSpace(MinecraftVersion)
        ? "Version not set"
        : $"Minecraft {MinecraftVersion}";
    public string LoaderLine => string.IsNullOrWhiteSpace(Model.LoaderVersion)
        ? $"{Loader} · {VersionLine}"
        : $"{Loader} {Model.LoaderVersion} · {VersionLine}";
    public string Details => $"{Loader} · {MinecraftVersion}";
    public string Initial => string.IsNullOrWhiteSpace(Name) ? "?" : Name[..1].ToUpperInvariant();
    public string ArtPresetId => Model.ArtPreset;
    public string AccentHex => Model.AccentHex;
    public bool IsPinned => Model.IsPinned;

    public string PlayTimeText
    {
        get
        {
            var span = TimeSpan.FromSeconds(Math.Max(0, Model.TotalPlayTimeSeconds));
            if (span.TotalSeconds < 60)
            {
                return "Not played yet";
            }

            if (span.TotalHours >= 1)
            {
                return $"{(int)span.TotalHours} h {span.Minutes} min played";
            }

            return $"{(int)span.TotalMinutes} min played";
        }
    }

    public string LastPlayedText => Model.LastPlayedAt is { } played
        ? $"Last played {played.LocalDateTime:MMM d, yyyy}"
        : "Never launched";

    public string Notes => string.IsNullOrWhiteSpace(Model.Notes) ? "No notes yet." : Model.Notes!;

    public IBrush ArtBrush => _artBrush;
    public IBrush GlowBrush => _glowBrush;
    public Color AccentColor => ToColor(Model.AccentHex);

    public Color ArtTopColor => ToColor(ArtPreset.Get(Model.ArtPreset).Top);
    public Color ArtMidColor => ToColor(ArtPreset.Get(Model.ArtPreset).Mid);
    public Color ArtGlowColor => ToColor(ArtPreset.Get(Model.ArtPreset).Glow);

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public void Update(MinecraftInstance model)
    {
        Model = model;
        _artBrush = BuildArtBrush(model);
        _glowBrush = BuildGlowBrush(model);
        OnPropertyChanged(string.Empty);
    }

    public void Refresh()
    {
        _artBrush = BuildArtBrush(Model);
        _glowBrush = BuildGlowBrush(Model);
        OnPropertyChanged(string.Empty);
    }

    public MinecraftInstance ToModel() => Model;

    private static LinearGradientBrush BuildArtBrush(MinecraftInstance model)
    {
        var preset = ArtPreset.Get(model.ArtPreset);
        return new LinearGradientBrush
        {
            StartPoint = new Avalonia.RelativePoint(0, 0, Avalonia.RelativeUnit.Relative),
            EndPoint = new Avalonia.RelativePoint(1, 1, Avalonia.RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(ToColor(preset.Top), 0),
                new GradientStop(ToColor(preset.Mid), 0.55),
                new GradientStop(WithAlpha(ToColor(model.AccentHex), 120), 1),
            },
        };
    }

    private static RadialGradientBrush BuildGlowBrush(MinecraftInstance model)
    {
        var preset = ArtPreset.Get(model.ArtPreset);
        return new RadialGradientBrush
        {
            Center = new Avalonia.RelativePoint(0.8, 0.1, Avalonia.RelativeUnit.Relative),
            GradientOrigin = new Avalonia.RelativePoint(0.8, 0.1, Avalonia.RelativeUnit.Relative),
            RadiusX = new Avalonia.RelativeScalar(0.9, Avalonia.RelativeUnit.Relative),
            RadiusY = new Avalonia.RelativeScalar(0.9, Avalonia.RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(WithAlpha(ToColor(preset.Glow), 150), 0),
                new GradientStop(Colors.Transparent, 1),
            },
        };
    }

    private static Color ToColor(string hex)
    {
        var rgba = RgbaColor.FromHex(hex);
        return Color.FromArgb(rgba.A, rgba.R, rgba.G, rgba.B);
    }

    private static Color WithAlpha(Color color, byte alpha) =>
        Color.FromArgb(alpha, color.R, color.G, color.B);
}
