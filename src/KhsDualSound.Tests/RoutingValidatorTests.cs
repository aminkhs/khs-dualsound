using KhsDualSound.App.Audio;
using KhsDualSound.App.Models;
using Xunit;

namespace KhsDualSound.Tests;

public class RoutingValidatorTests
{
    private static List<AudioDeviceInfo> SampleDevices() =>
    [
        new AudioDeviceInfo { Id = "dev-wired", Name = "Realtek Headphones", Kind = DeviceKind.WiredHeadphones },
        new AudioDeviceInfo { Id = "dev-bt", Name = "Sony Bluetooth", Kind = DeviceKind.Bluetooth, IsBluetooth = true },
        new AudioDeviceInfo { Id = "dev-vbcable", Name = "CABLE Input", Kind = DeviceKind.Virtual, IsVirtual = true, IsVbCable = true }
    ];

    [Fact]
    public void Validate_BlocksSelectingSameDeviceTwice()
    {
        var result = RoutingValidator.Validate(
            RoutingMode.LoopbackMirror, "dev-wired", "dev-wired", null, SampleDevices());

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Validate_BlocksVirtualHubDeviceAsOutput()
    {
        var result = RoutingValidator.Validate(
            RoutingMode.VirtualHub, "dev-vbcable", "dev-bt", "dev-vbcable", SampleDevices());

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Validate_AllowsDistinctPhysicalDevicesInVirtualHub()
    {
        var result = RoutingValidator.Validate(
            RoutingMode.VirtualHub, "dev-wired", "dev-bt", "dev-vbcable", SampleDevices());

        Assert.True(result.IsValid);
    }
}
