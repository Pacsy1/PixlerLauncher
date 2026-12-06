namespace Pixler.Core.Theming;

/// <summary>
/// Original, code-generated ambient art presets. No Mojang/Microsoft artwork is used.
/// </summary>
public sealed record ArtPreset(string Id, string Name, string Accent, string Top, string Mid, string Glow)
{
    public static readonly IReadOnlyList<ArtPreset> All =
    [
        new("aurora", "Aurora", "#7C6CFF", "#2B2450", "#151A2E", "#4C6BFF"),
        new("lagoon", "Lagoon", "#35C7C0", "#163B4A", "#0E1F2B", "#2AB5B0"),
        new("ember", "Ember", "#FF8A5B", "#4A2429", "#241520", "#FF6B57"),
        new("orchid", "Orchid", "#D979FF", "#3B2350", "#1D1530", "#B45CFF"),
        new("moss", "Moss", "#78D96B", "#203D2A", "#12201A", "#4FC06A"),
        new("glacier", "Glacier", "#58B8FF", "#1E3550", "#101C2E", "#3D9BFF"),
        new("dusk", "Dusk", "#FF7BA8", "#3F2440", "#1F1428", "#E85C8A"),
        new("sand", "Sand", "#E7C56B", "#443B22", "#211D15", "#D8AA45"),
    ];

    public static ArtPreset Get(string? id)
    {
        return All.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) ?? All[0];
    }

    public static ArtPreset PickRandom()
    {
        return All[System.Random.Shared.Next(All.Count)];
    }
}
