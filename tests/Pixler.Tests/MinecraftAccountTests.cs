using Pixler.Auth;

namespace Pixler.Tests;

public class MinecraftAccountTests
{
    [Fact]
    public void OfflineUuidIsDeterministicForSameName()
    {
        var first = MinecraftAccount.OfflineUuid("Steve");
        var second = MinecraftAccount.OfflineUuid("Steve");

        Assert.Equal(first, second);
        Assert.Equal(32, first.Length);
    }

    [Fact]
    public void OfflineUuidDiffersForDifferentNames()
    {
        Assert.NotEqual(MinecraftAccount.OfflineUuid("Steve"), MinecraftAccount.OfflineUuid("Alex"));
    }

    [Fact]
    public void OfflineUuidIsLowercaseHex()
    {
        var uuid = MinecraftAccount.OfflineUuid("Steve");

        Assert.True(uuid.All(c => char.IsAsciiHexDigit(c)), "UUID should only contain hex digits.");
        Assert.Equal(uuid.ToLowerInvariant(), uuid);
    }
}
