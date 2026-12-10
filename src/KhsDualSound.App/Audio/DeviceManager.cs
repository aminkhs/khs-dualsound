using System.Runtime.InteropServices;
using KhsDualSound.App.Models;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace KhsDualSound.App.Audio;

public sealed class DeviceManager : IMMNotificationClient, IDisposable
{
    private static readonly PropertyKey PkeyDeviceEnumeratorName =
        new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 24);

    private static readonly PropertyKey PkeyAudioEndpointFormFactor =
        new(new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 0);

    private readonly MMDeviceEnumerator _notificationEnumerator = new();
    private readonly object _debounceLock = new();
    private System.Threading.Timer? _debounceTimer;
    private bool _disposed;

    public event Action? DevicesChanged;

    public DeviceManager()
    {
        _notificationEnumerator.RegisterEndpointNotificationCallback(this);
    }

    public string? GetDefaultPlaybackDeviceId(out string? friendlyName)
    {
        friendlyName = null;
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var dev = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            friendlyName = dev.FriendlyName;
            return dev.ID;
        }
        catch
        {
            return null;
        }
    }

    public MMDevice? TryGetDeviceById(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
            return null;

        try
        {
            using var enumerator = new MMDeviceEnumerator();
            var dev = enumerator.GetDevice(deviceId);
            if (dev.State == DeviceState.Active)
                return dev;
            dev.Dispose();
            return null;
        }
        catch
        {
            return null;
        }
    }

    public List<AudioDeviceInfo> EnumeratePlaybackDevices()
    {
        using var enumerator = new MMDeviceEnumerator();
        string? defaultId = GetDefaultPlaybackDeviceId(out _);

        var captureDevices = new List<(string Id, string FriendlyName)>();
        foreach (var cap in SafeEnumerate(enumerator, DataFlow.Capture))
        {
            using (cap)
            {
                captureDevices.Add((cap.ID, cap.FriendlyName));
            }
        }

        var result = new List<AudioDeviceInfo>();
        foreach (var dev in SafeEnumerate(enumerator, DataFlow.Render))
        {
            using (dev)
            {
                try
                {
                    int sampleRate = 48000;
                    int channels = 2;
                    try
                    {
                        using var audioClient = dev.AudioClient;
                        var mix = audioClient.MixFormat;
                        sampleRate = mix.SampleRate;
                        channels = mix.Channels;
                    }
                    catch
                    {
                        // Keep fallback metadata
                    }

                    string enumeratorName = TryGetStringProperty(dev, PkeyDeviceEnumeratorName) ?? string.Empty;
                    int formFactor = TryGetIntProperty(dev, PkeyAudioEndpointFormFactor) ?? -1;
                    string name = dev.FriendlyName ?? "Unknown Audio Device";
                    string adapterName = string.Empty;
                    try { adapterName = dev.DeviceFriendlyName ?? string.Empty; } catch { }

                    var kind = ClassifyDevice(name, adapterName, enumeratorName, formFactor);
                    bool isVirtual = kind == DeviceKind.Virtual;
                    bool isVirtualHubCandidate = isVirtual && IsGenuineVirtualCable(name, enumeratorName);
                    bool isBluetooth = kind == DeviceKind.Bluetooth;
                    bool isVbCable = isVirtual && name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase);

                    string? pairedCaptureId = null;
                    bool useLoopback = isVirtual;

                    if (isVirtual)
                    {
                        if (isVbCable)
                        {
                            pairedCaptureId = captureDevices
                                .FirstOrDefault(c => c.FriendlyName.Contains("CABLE Output", StringComparison.OrdinalIgnoreCase)).Id;
                        }
                        else if (name.Contains("VoiceMeeter", StringComparison.OrdinalIgnoreCase))
                        {
                            pairedCaptureId = captureDevices
                                .FirstOrDefault(c => c.FriendlyName.Contains("VoiceMeeter Output", StringComparison.OrdinalIgnoreCase)).Id;
                        }
                        else if (name.Contains("Hi-Fi Cable", StringComparison.OrdinalIgnoreCase))
                        {
                            pairedCaptureId = captureDevices
                                .FirstOrDefault(c => c.FriendlyName.Contains("Hi-Fi Cable Output", StringComparison.OrdinalIgnoreCase)).Id;
                        }

                        if (!string.IsNullOrEmpty(pairedCaptureId))
                        {
                            useLoopback = false;
                        }
                    }

                    result.Add(new AudioDeviceInfo
                    {
                        Id = dev.ID,
                        Name = name,
                        Kind = kind,
                        SampleRate = sampleRate,
                        Channels = channels,
                        IsDefault = string.Equals(dev.ID, defaultId, StringComparison.OrdinalIgnoreCase),
                        IsVirtual = isVirtual,
                        IsVirtualHubCandidate = isVirtualHubCandidate,
                        IsBluetooth = isBluetooth,
                        IsVbCable = isVbCable,
                        PairedCaptureDeviceId = pairedCaptureId,
                        UseLoopbackCapture = useLoopback
                    });
                }
                catch
                {
                    // Skip transient/unreadable device
                }
            }
        }

        return result
            .OrderByDescending(d => d.IsDefault)
            .ThenBy(d => d.IsVirtual ? 1 : 0)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static List<MMDevice> SafeEnumerate(MMDeviceEnumerator enumerator, DataFlow flow)
    {
        try
        {
            return enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active).ToList();
        }
        catch
        {
            return new List<MMDevice>();
        }
    }

    internal static bool IsGenuineVirtualCable(string friendlyName, string enumeratorName)
    {
        string lowerName = friendlyName.ToLowerInvariant();
        string lowerEnum = enumeratorName.ToLowerInvariant();
        return lowerName.Contains("cable input") ||
               lowerName.Contains("vb-audio") ||
               lowerName.Contains("hi-fi cable") ||
               lowerName.Contains("voicemeeter") ||
               lowerName.Contains("virtual audio cable") ||
               lowerName.Contains("blackhole") ||
               lowerEnum.Contains("vbaudio");
    }

    internal static DeviceKind ClassifyDevice(
        string friendlyName,
        string deviceFriendlyName,
        string enumeratorName,
        int formFactor)
    {
        string lowerName = friendlyName.ToLowerInvariant();
        string lowerAdapter = deviceFriendlyName.ToLowerInvariant();
        string lowerEnum = enumeratorName.ToLowerInvariant();

        if (lowerName.Contains("cable input") ||
            lowerName.Contains("vb-audio") ||
            lowerName.Contains("hi-fi cable") ||
            lowerName.Contains("voicemeeter") ||
            lowerName.Contains("virtual audio") ||
            lowerName.Contains("nvidia virtual") ||
            lowerName.Contains("steam streaming") ||
            lowerName.Contains("blackhole") ||
            lowerEnum.Contains("vbaudio") ||
            lowerEnum.Contains("steamstreaming"))
        {
            return DeviceKind.Virtual;
        }

        if (lowerEnum.Contains("bthenum") ||
            lowerEnum.Contains("bthhfenum") ||
            lowerEnum.Contains("bthle") ||
            lowerEnum.Contains("bth") ||
            lowerEnum.Contains("2101c4c0-2c15-4035-a0d0-eec3c2277b11") ||
            lowerAdapter.Contains("bluetooth") ||
            lowerAdapter.Contains("bth") ||
            lowerAdapter.Contains("a2dp") ||
            lowerAdapter.Contains("hands-free") ||
            lowerName.Contains("bluetooth") ||
            lowerName.Contains("airpods") ||
            lowerName.Contains("buds") ||
            lowerName.Contains("jbl") ||
            lowerName.Contains("soundcore") ||
            lowerName.Contains("galaxy buds") ||
            lowerName.Contains("wh-1000") ||
            lowerName.Contains("wf-1000") ||
            lowerName.Contains("freebuds") ||
            lowerName.Contains("hands-free") ||
            lowerName.Contains("tws"))
        {
            return DeviceKind.Bluetooth;
        }

        // EndpointFormFactor values: 3=Headphones, 4=Microphone, 5=Headset, 1=Speakers, 9=HDMI, 10=SPDIF
        if (formFactor == 3 || formFactor == 5 ||
            lowerName.Contains("headphone") ||
            lowerName.Contains("headset") ||
            lowerName.Contains("earphone"))
        {
            return DeviceKind.WiredHeadphones;
        }

        if (lowerEnum.StartsWith("usb") || lowerName.Contains("usb"))
            return DeviceKind.Usb;

        if (formFactor == 9 || lowerName.Contains("hdmi") || lowerName.Contains("displayport") || lowerName.Contains("nvidia high definition") || lowerName.Contains("amd high definition"))
            return DeviceKind.Hdmi;

        if (formFactor == 1 || lowerName.Contains("speaker") || lowerName.Contains("realtek"))
            return DeviceKind.Speaker;

        return DeviceKind.Other;
    }

    public static int? TryFindWaveOutDeviceNumber(string friendlyName)
    {
        if (string.IsNullOrWhiteSpace(friendlyName))
            return null;

        try
        {
            int count = WaveOut.DeviceCount;
            string prefix31 = friendlyName.Length > 31 ? friendlyName[..31] : friendlyName;

            for (int i = 0; i < count; i++)
            {
                var caps = WaveOut.GetCapabilities(i);
                string prod = caps.ProductName ?? string.Empty;
                if (string.IsNullOrWhiteSpace(prod))
                    continue;

                if (string.Equals(prod, prefix31, StringComparison.OrdinalIgnoreCase) ||
                    friendlyName.StartsWith(prod, StringComparison.OrdinalIgnoreCase) ||
                    prod.Contains(friendlyName, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
        }
        catch
        {
        }

        return null;
    }

    private static string? TryGetStringProperty(MMDevice dev, PropertyKey key)
    {
        try
        {
            if (dev.Properties.Contains(key))
            {
                return dev.Properties[key].Value?.ToString();
            }
        }
        catch
        {
        }
        return null;
    }

    private static int? TryGetIntProperty(MMDevice dev, PropertyKey key)
    {
        try
        {
            if (dev.Properties.Contains(key))
            {
                object? val = dev.Properties[key].Value;
                if (val != null)
                    return Convert.ToInt32(val);
            }
        }
        catch
        {
        }
        return null;
    }

    private void ScheduleRefresh()
    {
        if (_disposed) return;
        lock (_debounceLock)
        {
            _debounceTimer?.Dispose();
            _debounceTimer = new System.Threading.Timer(_ =>
            {
                if (!_disposed)
                    DevicesChanged?.Invoke();
            }, null, 250, Timeout.Infinite);
        }
    }

    public void OnDeviceStateChanged(string deviceId, DeviceState newState) => ScheduleRefresh();
    public void OnDeviceAdded(string pwstrDeviceId) => ScheduleRefresh();
    public void OnDeviceRemoved(string deviceId) => ScheduleRefresh();
    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
    {
        if (flow == DataFlow.Render)
            ScheduleRefresh();
    }
    public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) => ScheduleRefresh();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        lock (_debounceLock)
        {
            _debounceTimer?.Dispose();
            _debounceTimer = null;
        }
        try
        {
            _notificationEnumerator.UnregisterEndpointNotificationCallback(this);
        }
        catch
        {
        }
        _notificationEnumerator.Dispose();
    }
}
