using System.Runtime.InteropServices;
using KhsDualSound.App.Audio;
using KhsDualSound.App.Models;
using Xunit;

namespace KhsDualSound.Tests;

public class DeviceSelectionAndClassificationTests
{
    [Fact]
    public void SanitizePhysicalSelections_HealsPoisonedVirtualDeviceInOutputB_WhenOnlyOnePhysicalExists()
    {
        var devices = new List<AudioDeviceInfo>
        {
            new() { Id = "realtek", Name = "Speakers (Realtek(R) Audio)", IsDefault = true, IsVirtual = false },
            new() { Id = "steam-mic", Name = "Speakers (Steam Streaming Microphone)", IsVirtual = true, IsVirtualHubCandidate = false }
        };

        var (outA, outB, changed) = AudioEngine.SanitizePhysicalSelections("realtek", "steam-mic", devices);

        Assert.True(changed);
        Assert.Equal("realtek", outA);
        Assert.Null(outB);
    }

    [Fact]
    public void SanitizePhysicalSelections_ReplacesPoisonedVirtualDeviceWithSecondPhysicalDevice()
    {
        var devices = new List<AudioDeviceInfo>
        {
            new() { Id = "realtek", Name = "Speakers (Realtek(R) Audio)", IsDefault = true, IsVirtual = false },
            new() { Id = "bt-jbl", Name = "Headphones (JBL TOUR PRO 2)", IsBluetooth = true, IsVirtual = false },
            new() { Id = "steam-mic", Name = "Speakers (Steam Streaming Microphone)", IsVirtual = true, IsVirtualHubCandidate = false }
        };

        var (outA, outB, changed) = AudioEngine.SanitizePhysicalSelections("realtek", "steam-mic", devices);

        Assert.True(changed);
        Assert.Equal("realtek", outA);
        Assert.Equal("bt-jbl", outB);
    }

    [Fact]
    public void ClassifyDevice_DetectsAmdBluetoothOffloadAndGenuineVirtualCables()
    {
        var btKind = DeviceManager.ClassifyDevice(
            friendlyName: "Headphones (JBL TOUR PRO 2)",
            deviceFriendlyName: "AMD Bluetooth Render Audio Device",
            enumeratorName: "{2101C4C0-2C15-4035-A0D0-EEC3C2277B11}",
            formFactor: 3);

        Assert.Equal(DeviceKind.Bluetooth, btKind);

        Assert.False(DeviceManager.IsGenuineVirtualCable("Speakers (Steam Streaming Microphone)", "SteamStreaming"));
        Assert.True(DeviceManager.IsGenuineVirtualCable("CABLE Input (VB-Audio Virtual Cable)", "VBAudioVACWDM"));
    }

    [Fact]
    public void FormatAudioException_Explains0x8889000AInPersian()
    {
        var ex = new COMException("Exception from HRESULT: 0x8889000A", unchecked((int)0x8889000A));
        string formatted = OutputPipeline.FormatAudioException("Headphones (JBL TOUR PRO 2)", ex);

        Assert.Contains("0x8889000A", formatted);
        Assert.Contains("Exclusive Mode", formatted);
        Assert.Contains("JBL TOUR PRO 2", formatted);
    }
}
