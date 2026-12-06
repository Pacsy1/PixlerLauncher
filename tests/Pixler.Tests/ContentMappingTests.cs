using Pixler.Content;

namespace Pixler.Tests;

public class ContentMappingTests
{
    [Theory]
    [InlineData(ContentKind.Mod, "mod")]
    [InlineData(ContentKind.Modpack, "modpack")]
    [InlineData(ContentKind.ResourcePack, "resourcepack")]
    [InlineData(ContentKind.Shader, "shader")]
    [InlineData(ContentKind.DataPack, "datapack")]
    public void ModrinthTypeMapsKindToModrinthProjectType(ContentKind kind, string expected)
    {
        Assert.Equal(expected, ContentMapping.ModrinthType(kind));
    }

    [Theory]
    [InlineData("modpack", ContentKind.Modpack)]
    [InlineData("resourcepack", ContentKind.ResourcePack)]
    [InlineData("shader", ContentKind.Shader)]
    [InlineData("datapack", ContentKind.DataPack)]
    [InlineData(null, ContentKind.Mod)]
    [InlineData("unknown", ContentKind.Mod)]
    public void FromModrinthTypeMapsProjectTypeToKind(string? type, ContentKind expected)
    {
        Assert.Equal(expected, ContentMapping.FromModrinthType(type));
    }

    [Theory]
    [InlineData(ContentKind.Mod, 6)]
    [InlineData(ContentKind.Modpack, 4471)]
    [InlineData(ContentKind.ResourcePack, 12)]
    [InlineData(ContentKind.Shader, 6945)]
    [InlineData(ContentKind.DataPack, 6552)]
    public void CurseForgeClassIdMapsKindToClassId(ContentKind kind, int expected)
    {
        Assert.Equal(expected, ContentMapping.CurseForgeClassId(kind));
    }

    [Fact]
    public void NormalizeLoaderNormalizesKnownLoaders()
    {
        Assert.Null(ContentMapping.NormalizeLoader("Vanilla"));
        Assert.Equal("fabric", ContentMapping.NormalizeLoader("FABRIC"));
        Assert.Equal("quilt", ContentMapping.NormalizeLoader("Quilt"));
        Assert.Equal("forge", ContentMapping.NormalizeLoader("Forge"));
        Assert.Equal("neoforge", ContentMapping.NormalizeLoader("NeoForge"));
        Assert.Null(ContentMapping.NormalizeLoader(null));
    }
}
