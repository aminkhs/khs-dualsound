using KhsDualSound.App.Models;
using KhsDualSound.App.Services;
using Xunit;

namespace KhsDualSound.Tests;

public class SettingsServiceTests : IDisposable
{
    private readonly string _tempDir;

    public SettingsServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "KhsDualSoundTests_" + Guid.NewGuid().ToString("N"));
    }

    [Fact]
    public void SaveAndLoadSettings_RoundTripsValues()
    {
        var svc = new SettingsService(_tempDir);
        var settings = svc.LoadSettings();
        Assert.NotEmpty(settings.Presets);

        settings.Mode = RoutingMode.VirtualHub;
        settings.BufferMs = 30;
        settings.Theme = ThemeMode.Dark;
        settings.OutputA.DeviceId = "dev-a";
        settings.OutputB.DelayMs = 155;
        svc.SaveSettings(settings);

        var reloaded = svc.LoadSettings();
        Assert.Equal(RoutingMode.VirtualHub, reloaded.Mode);
        Assert.Equal(30, reloaded.BufferMs);
        Assert.Equal(ThemeMode.Dark, reloaded.Theme);
        Assert.Equal("dev-a", reloaded.OutputA.DeviceId);
        Assert.Equal(155, reloaded.OutputB.DelayMs);
    }

    [Fact]
    public void RecoveryState_SaveLoadAndClear()
    {
        var svc = new SettingsService(_tempDir);
        Assert.Null(svc.LoadRecoveryState());

        svc.SaveRecoveryState(new RecoveryState
        {
            PreviousDefaultDeviceId = "prev-id",
            PreviousDefaultDeviceName = "Realtek Speakers",
            VirtualDeviceId = "vbcable-id"
        });

        var loaded = svc.LoadRecoveryState();
        Assert.NotNull(loaded);
        Assert.Equal("prev-id", loaded!.PreviousDefaultDeviceId);

        svc.ClearRecoveryState();
        Assert.Null(svc.LoadRecoveryState());
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
