using Pixler.Core.Services;

namespace Pixler.Tests;

public class AppPathsTests
{
    [Fact]
    public void UsesPortableDataWhenFlagExists()
    {
        var temp = Directory.CreateTempSubdirectory("pixler-test-");
        try
        {
            File.WriteAllText(Path.Combine(temp.FullName, "portable.flag"), string.Empty);

            var paths = new AppPaths(temp.FullName);

            Assert.True(paths.IsPortable);
            Assert.Equal(Path.Combine(temp.FullName, "portable-data"), paths.DataRoot);
            Assert.Equal(Path.Combine(temp.FullName, "portable-data", "config"), paths.ConfigDirectory);
            Assert.Equal(Path.Combine(temp.FullName, "portable-data", "logs"), paths.LogsDirectory);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Fact]
    public void EnsureCreatedCreatesKnownDirectories()
    {
        var temp = Directory.CreateTempSubdirectory("pixler-test-");
        try
        {
            File.WriteAllText(Path.Combine(temp.FullName, "portable.flag"), string.Empty);
            var paths = new AppPaths(temp.FullName);

            paths.EnsureCreated();

            Assert.True(Directory.Exists(paths.DataRoot));
            Assert.True(Directory.Exists(paths.ConfigDirectory));
            Assert.True(Directory.Exists(paths.LogsDirectory));
            Assert.True(Directory.Exists(paths.InstancesDirectory));
            Assert.True(Directory.Exists(paths.CacheDirectory));
            Assert.True(Directory.Exists(paths.PluginsDirectory));
            Assert.True(Directory.Exists(paths.ThemesDirectory));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }
}
