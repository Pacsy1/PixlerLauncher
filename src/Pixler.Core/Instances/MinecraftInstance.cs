namespace Pixler.Core.Instances;

public sealed class MinecraftInstance
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "New instance";
    public string? IconPath { get; set; }
    public string MinecraftVersion { get; set; } = "Latest release";
    public string Loader { get; set; } = "Vanilla";
    public string? LoaderVersion { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastPlayedAt { get; set; }
    public long TotalPlayTimeSeconds { get; set; }

    /// <summary>Order in dock/pinned list. Lower = earlier.</summary>
    public int SortOrder { get; set; }
}
