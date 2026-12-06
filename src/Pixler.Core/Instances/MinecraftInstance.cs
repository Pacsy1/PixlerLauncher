namespace Pixler.Core.Instances;

public sealed class MinecraftInstance
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "New instance";
    public string? IconPath { get; set; }

    /// <summary>Named ambient artwork preset (used when no custom icon is set).</summary>
    public string ArtPreset { get; set; } = "aurora";

    /// <summary>Accent color extracted/derived from the instance art.</summary>
    public string AccentHex { get; set; } = "#7C6CFF";

    public string MinecraftVersion { get; set; } = "";
    public string Loader { get; set; } = "Vanilla";
    public string? LoaderVersion { get; set; }

    public string? JavaPath { get; set; }
    public int MinMemoryMb { get; set; } = 1024;
    public int MaxMemoryMb { get; set; } = 4096;
    public string? JvmArgs { get; set; }
    public string? Notes { get; set; }

    public bool IsPinned { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastPlayedAt { get; set; }
    public long TotalPlayTimeSeconds { get; set; }

    /// <summary>Order in dock/pinned list. Lower = earlier.</summary>
    public int SortOrder { get; set; }
}
