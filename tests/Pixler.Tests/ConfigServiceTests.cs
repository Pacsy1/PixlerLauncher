using Pixler.Core.Config;
using Pixler.Core.Services;

namespace Pixler.Tests;

public class ConfigServiceTests
{
    [Fact]
    public async Task LoadAsyncCreatesDefaultConfigWhenMissing()
    {
        var temp = Directory.CreateTempSubdirectory("pixler-test-");
        try
        {
            File.WriteAllText(Path.Combine(temp.FullName, "portable.flag"), string.Empty);
            var paths = new AppPaths(temp.FullName);
            var service = new ConfigService(paths);

            var config = await service.LoadAsync();

            Assert.Equal("Deepslate", config.Ui.Theme);
            Assert.Equal("Subtle", config.Animations.Preset);
            Assert.True(File.Exists(Path.Combine(paths.ConfigDirectory, "config.json")));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task LoadAsyncNormalizesInvalidValues()
    {
        var temp = Directory.CreateTempSubdirectory("pixler-test-");
        try
        {
            File.WriteAllText(Path.Combine(temp.FullName, "portable.flag"), string.Empty);
            var paths = new AppPaths(temp.FullName);
            paths.EnsureCreated();
            var configPath = Path.Combine(paths.ConfigDirectory, "config.json");
            await File.WriteAllTextAsync(configPath, """
            {
              "ui": { "theme": "", "windowWidth": 10, "windowHeight": 10 },
              "animations": { "preset": "wild", "speedMultiplier": 99 },
              "java": { "mode": "nope", "minMemoryMb": 1, "maxMemoryMb": 0 },
              "network": { "maxParallelDownloads": 999 },
              "updates": { "channel": "nightly" }
            }
            """);

            var service = new ConfigService(paths);
            var config = await service.LoadAsync();

            Assert.Equal("Deepslate", config.Ui.Theme);
            Assert.Equal(960, config.Ui.WindowWidth);
            Assert.Equal(600, config.Ui.WindowHeight);
            Assert.Equal("Subtle", config.Animations.Preset);
            Assert.Equal(2.0, config.Animations.SpeedMultiplier);
            Assert.Equal("auto", config.Java.Mode);
            Assert.Equal(256, config.Java.MinMemoryMb);
            Assert.True(config.Java.MaxMemoryMb >= config.Java.MinMemoryMb);
            Assert.Equal(32, config.Network.MaxParallelDownloads);
            Assert.Equal("stable", config.Updates.Channel);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }
}
