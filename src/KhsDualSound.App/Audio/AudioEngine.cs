using System.Runtime.InteropServices;
using KhsDualSound.App.Models;
using KhsDualSound.App.Services;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace KhsDualSound.App.Audio;

public sealed class AudioEngine : IDisposable
{
    private static readonly Guid SubtypeIeeeFloat = new("00000003-0000-0010-8000-00aa00389b71");
    private static readonly Guid SubtypePcm = new("00000001-0000-0010-8000-00aa00389b71");

    private readonly DeviceManager _deviceManager;
    private readonly PolicyConfigClient _policyConfig;
    private readonly SettingsService _settingsService;
    private readonly SyncTestGenerator _syncGenerator = new();
    private readonly object _stateLock = new();

    private AppSettings _settings;
    private volatile bool _isRunning;
    private volatile RoutingMode _activeMode;
    private int _captureSampleRate = 48000;
    private string? _activeVirtualDeviceId;
    private string? _previousDefaultDeviceId;

    private IWaveIn? _capture;
    private MMDevice? _captureDevice;
    private WaveFormat? _captureFormat;
    private volatile OutputPipeline? _pipelineA;
    private volatile OutputPipeline? _pipelineB;
    private volatile MMDevice? _mirrorEndpointA;

    private ChannelConnectionState _stateA = ChannelConnectionState.Idle;
    private ChannelConnectionState _stateB = ChannelConnectionState.Idle;
    private bool _expectingReconnectA;
    private bool _expectingReconnectB;

    private float[] _normScratch = new float[8192];
    private bool _disposed;

    public event Action<EngineSnapshot>? StateChanged;
    public event Action<ToastMessage>? ToastRaised;

    public AudioEngine(
        DeviceManager deviceManager,
        PolicyConfigClient policyConfig,
        SettingsService settingsService)
    {
        _deviceManager = deviceManager ?? throw new ArgumentNullException(nameof(deviceManager));
        _policyConfig = policyConfig ?? throw new ArgumentNullException(nameof(policyConfig));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));

        _settings = _settingsService.LoadSettings();
        if (EnsureInitialDeviceSelections())
        {
            _settingsService.SaveSettings(_settings);
        }

        _deviceManager.DevicesChanged += OnDevicesChanged;
    }

    public AppSettings GetSettings()
    {
        lock (_stateLock)
        {
            return _settings;
        }
    }

    public EngineSnapshot GetSnapshot()
    {
        var devices = _deviceManager.EnumeratePlaybackDevices();
        var virtualDevices = devices.Where(d => d.IsVirtualHubCandidate).ToList();
        var recovery = _settingsService.LoadRecoveryState();

        lock (_stateLock)
        {
            if (!_isRunning && EnsureInitialDeviceSelections(devices))
            {
                _settingsService.SaveSettings(_settings);
            }

            var resolvedVirtual = ResolveVirtualHubDevice(devices);
            var devA = devices.FirstOrDefault(d => string.Equals(d.Id, _settings.OutputA.DeviceId, StringComparison.OrdinalIgnoreCase));
            var devB = devices.FirstOrDefault(d => string.Equals(d.Id, _settings.OutputB.DeviceId, StringComparison.OrdinalIgnoreCase));

            int volA = _settings.OutputA.VolumePercent;
            bool muteA = _settings.OutputA.Muted;
            if (_isRunning && _activeMode == RoutingMode.LoopbackMirror && _mirrorEndpointA != null)
            {
                try
                {
                    volA = (int)Math.Round(_mirrorEndpointA.AudioEndpointVolume.MasterVolumeLevelScalar * 100f);
                    muteA = _mirrorEndpointA.AudioEndpointVolume.Mute;
                }
                catch { }
            }

            string statusText = _isRunning
                ? (_stateA == ChannelConnectionState.Reconnecting || _stateB == ChannelConnectionState.Reconnecting
                    ? "در حال انتظار اتصال مجدد"
                    : "پخش دوگانه فعال")
                : "متوقف";

            return new EngineSnapshot
            {
                IsRunning = _isRunning,
                Mode = _settings.Mode,
                CaptureSampleRate = _isRunning ? _captureSampleRate : (devA?.SampleRate ?? 48000),
                BufferMs = _settings.BufferMs,
                StatusText = statusText,
                ActiveVirtualDeviceId = resolvedVirtual?.Id,
                VirtualDriverAvailable = virtualDevices.Count > 0,
                VbCableAvailable = virtualDevices.Any(d => d.IsVbCable),
                PendingRecovery = !_isRunning ? recovery : null,
                OutputA = new OutputRuntimeState
                {
                    DeviceId = _settings.OutputA.DeviceId,
                    DeviceName = devA?.Name ?? _pipelineA?.DeviceName ?? "انتخاب نشده",
                    VolumePercent = volA,
                    Muted = muteA,
                    DelayMs = _activeMode == RoutingMode.LoopbackMirror && _isRunning ? 0 : _settings.OutputA.DelayMs,
                    SampleRate = _pipelineA?.OutputSampleRate ?? devA?.SampleRate ?? 48000,
                    ConnectionState = _isRunning ? _stateA : (devA != null ? ChannelConnectionState.Idle : ChannelConnectionState.Error),
                    VolumeControllable = true,
                    DelayControllable = !(_settings.Mode == RoutingMode.LoopbackMirror),
                    DriftPpm = _pipelineA?.DriftPpm ?? 0
                },
                OutputB = new OutputRuntimeState
                {
                    DeviceId = _settings.OutputB.DeviceId,
                    DeviceName = devB?.Name ?? _pipelineB?.DeviceName ?? "انتخاب نشده",
                    VolumePercent = _settings.OutputB.VolumePercent,
                    Muted = _settings.OutputB.Muted,
                    DelayMs = _settings.OutputB.DelayMs,
                    SampleRate = _pipelineB?.OutputSampleRate ?? devB?.SampleRate ?? 48000,
                    ConnectionState = _isRunning ? _stateB : (devB != null ? ChannelConnectionState.Idle : ChannelConnectionState.Error),
                    VolumeControllable = true,
                    DelayControllable = true,
                    DriftPpm = _pipelineB?.DriftPpm ?? 0
                },
                Devices = devices,
                VirtualDevices = virtualDevices,
                Settings = _settings
            };
        }
    }

    public LevelMeterPayload GetLevels()
    {
        // Lock-free snapshot of volatile references so 30fps UI timer never blocks on audio operations
        bool running = _isRunning;
        RoutingMode mode = _activeMode;
        var pipeA = _pipelineA;
        var pipeB = _pipelineB;
        var mirrorA = _mirrorEndpointA;

        float peakA = 0f;
        float rmsA = 0f;
        double driftA = 0;

        if (running)
        {
            if (mode == RoutingMode.VirtualHub && pipeA != null)
            {
                peakA = pipeA.PeakLevel;
                rmsA = pipeA.RmsLevel;
                driftA = pipeA.DriftPpm;
            }
            else if (mode == RoutingMode.LoopbackMirror && mirrorA != null)
            {
                try
                {
                    peakA = Math.Clamp(mirrorA.AudioMeterInformation.MasterPeakValue, 0f, 1f);
                    rmsA = peakA * 0.72f;
                }
                catch { }
            }
        }

        return new LevelMeterPayload
        {
            PeakA = peakA,
            RmsA = rmsA,
            PeakB = running && pipeB != null ? pipeB.PeakLevel : 0f,
            RmsB = running && pipeB != null ? pipeB.RmsLevel : 0f,
            DriftPpmA = driftA,
            DriftPpmB = running && pipeB != null ? pipeB.DriftPpm : 0
        };
    }

    public (bool Ok, string? Error) Start()
    {
        lock (_stateLock)
        {
            if (_isRunning)
                return (true, null);

            var devices = _deviceManager.EnumeratePlaybackDevices();
            if (EnsureInitialDeviceSelections(devices))
            {
                _settingsService.SaveSettings(_settings);
            }
            var virtualHub = ResolveVirtualHubDevice(devices);

            var validation = RoutingValidator.Validate(
                _settings.Mode,
                _settings.OutputA.DeviceId,
                _settings.OutputB.DeviceId,
                virtualHub?.Id,
                devices);

            if (!validation.IsValid)
            {
                return (false, validation.ErrorMessage);
            }

            _activeMode = _settings.Mode;
            try
            {
                if (_settings.Mode == RoutingMode.VirtualHub)
                {
                    StartVirtualHubLocked(virtualHub!, devices);
                }
                else
                {
                    StartLoopbackMirrorLocked(devices);
                }

                _isRunning = true;
            }
            catch (Exception ex)
            {
                AppLogger.Error("AudioEngine.Start failed", ex);
                CleanupPlaybackLocked(restoreDefaultDevice: true);
                return (false, ex.Message);
            }
        }

        StateChanged?.Invoke(GetSnapshot());
        RaiseToast("success", "پخش دوگانه فعال شد", "صدا همزمان روی هر دو خروجی در حال پخش است.");
        return (true, null);
    }

    public void Stop(bool silent = false)
    {
        bool wasRunning;
        bool hadPreviousDefault;
        lock (_stateLock)
        {
            wasRunning = _isRunning;
            hadPreviousDefault = !string.IsNullOrWhiteSpace(_previousDefaultDeviceId);
            CleanupPlaybackLocked(restoreDefaultDevice: true);
        }

        if (wasRunning)
        {
            StateChanged?.Invoke(GetSnapshot());
            if (!silent)
            {
                RaiseToast("info", "پخش دوگانه متوقف شد",
                    hadPreviousDefault
                        ? "خروجی پیش‌فرض ویندوز به حالت قبل بازگردانده شد."
                        : null);
            }
        }
    }

    public (bool Ok, string? Error) Toggle()
    {
        bool running;
        lock (_stateLock) running = _isRunning;

        if (running)
        {
            Stop();
            return (true, null);
        }
        return Start();
    }

    public void TriggerSyncTest()
    {
        lock (_stateLock)
        {
            if (!_isRunning)
                return;

            if (_activeMode == RoutingMode.VirtualHub)
            {
                _syncGenerator.Trigger();
            }
            else if (_mirrorEndpointA != null)
            {
                // Play short pulse directly on Output A so Loopback captures it and sends it through Output B's DelayLine
                var dev = _mirrorEndpointA;
                _ = Task.Run(() =>
                {
                    try
                    {
                        int rate = dev.AudioClient.MixFormat.SampleRate;
                        float[] samples = SyncTestGenerator.CreateStandalonePulseBuffer(rate);
                        using var provider = new RawArraySampleProvider(samples, rate);
                        using var player = new WasapiOut(dev, AudioClientShareMode.Shared, true, 15);
                        player.Init(provider);
                        player.Play();
                        Thread.Sleep(180);
                        player.Stop();
                    }
                    catch
                    {
                    }
                });
            }
        }

        RaiseToast("info", "پالس همگام‌سازی ارسال شد", "با تنظیم Delay، صدای اکو بین دو خروجی را به صفر برسانید.");
    }

    public void SwapOutputs()
    {
        bool restartNeeded;
        lock (_stateLock)
        {
            var prevA = _settings.OutputA;
            _settings.OutputA = _settings.OutputB;
            _settings.OutputB = prevA;
            _settingsService.SaveSettings(_settings);
            restartNeeded = _isRunning;
        }

        if (restartNeeded)
        {
            Stop(silent: true);
            Start();
        }
        else
        {
            StateChanged?.Invoke(GetSnapshot());
        }
    }

    public void SetMode(RoutingMode mode)
    {
        bool restartNeeded;
        lock (_stateLock)
        {
            if (_settings.Mode == mode)
                return;
            _settings.Mode = mode;
            _settingsService.SaveSettings(_settings);
            restartNeeded = _isRunning;
        }

        if (restartNeeded)
        {
            Stop(silent: true);
            var res = Start();
            if (!res.Ok && res.Error != null)
                RaiseToast("warning", "نیاز به بررسی دستگاه‌ها", res.Error);
        }
        else
        {
            StateChanged?.Invoke(GetSnapshot());
        }
    }

    public void SetOutputDevice(string channel, string deviceId)
    {
        bool restartNeeded;
        lock (_stateLock)
        {
            if (channel.Equals("A", StringComparison.OrdinalIgnoreCase))
                _settings.OutputA.DeviceId = deviceId;
            else
                _settings.OutputB.DeviceId = deviceId;

            _settingsService.SaveSettings(_settings);
            restartNeeded = _isRunning;
        }

        if (restartNeeded)
        {
            Stop(silent: true);
            var res = Start();
            if (!res.Ok && res.Error != null)
                RaiseToast("error", "خطا در تغییر خروجی", res.Error);
        }
        else
        {
            StateChanged?.Invoke(GetSnapshot());
        }
    }

    public void SetVolume(string channel, int volumePercent)
    {
        lock (_stateLock)
        {
            if (channel.Equals("A", StringComparison.OrdinalIgnoreCase))
            {
                int max = (_isRunning && _activeMode == RoutingMode.LoopbackMirror) ? 100 : 120;
                int clamped = Math.Clamp(volumePercent, 0, max);
                _settings.OutputA.VolumePercent = clamped;

                if (_isRunning && _activeMode == RoutingMode.VirtualHub)
                    _pipelineA?.SetVolumePercent(clamped);
                else if (_isRunning && _activeMode == RoutingMode.LoopbackMirror && _mirrorEndpointA != null)
                {
                    try { _mirrorEndpointA.AudioEndpointVolume.MasterVolumeLevelScalar = clamped / 100f; } catch { }
                }
            }
            else
            {
                int clamped = Math.Clamp(volumePercent, 0, 120);
                _settings.OutputB.VolumePercent = clamped;
                _pipelineB?.SetVolumePercent(clamped);
            }
            _settingsService.ScheduleSave(_settings);
        }
    }

    public void SetMuted(string channel, bool muted)
    {
        lock (_stateLock)
        {
            if (channel.Equals("A", StringComparison.OrdinalIgnoreCase))
            {
                _settings.OutputA.Muted = muted;
                if (_isRunning && _activeMode == RoutingMode.VirtualHub)
                    _pipelineA?.SetMuted(muted);
                else if (_isRunning && _activeMode == RoutingMode.LoopbackMirror && _mirrorEndpointA != null)
                {
                    try { _mirrorEndpointA.AudioEndpointVolume.Mute = muted; } catch { }
                }
            }
            else
            {
                _settings.OutputB.Muted = muted;
                _pipelineB?.SetMuted(muted);
            }
            _settingsService.SaveSettings(_settings);
        }
        StateChanged?.Invoke(GetSnapshot());
    }

    public void SetDelayMs(string channel, int delayMs)
    {
        int clamped = Math.Clamp(delayMs, 0, DelayLine.MaxDelayMs);
        lock (_stateLock)
        {
            if (channel.Equals("A", StringComparison.OrdinalIgnoreCase))
            {
                _settings.OutputA.DelayMs = clamped;
                _pipelineA?.SetDelayMs(clamped);
            }
            else
            {
                _settings.OutputB.DelayMs = clamped;
                _pipelineB?.SetDelayMs(clamped);
            }
            _settingsService.ScheduleSave(_settings);
        }
        StateChanged?.Invoke(GetSnapshot());
    }

    public void UpdateAdvancedSettings(int bufferMs, string? virtualDeviceId, ThemeMode theme, bool startWithWindows, bool hotkeyEnabled, string hotkey)
    {
        bool restartNeeded = false;
        lock (_stateLock)
        {
            int newBuffer = Math.Clamp(bufferMs, 10, 40);
            if (_settings.BufferMs != newBuffer || !string.Equals(_settings.VirtualDeviceId, virtualDeviceId, StringComparison.OrdinalIgnoreCase))
            {
                restartNeeded = _isRunning;
            }

            _settings.BufferMs = newBuffer;
            _settings.VirtualDeviceId = virtualDeviceId;
            _settings.Theme = theme;
            _settings.StartWithWindows = startWithWindows;
            _settings.GlobalHotkeyEnabled = hotkeyEnabled;
            _settings.GlobalHotkey = hotkey;
            _settingsService.SaveSettings(_settings);
        }

        if (restartNeeded)
        {
            Stop(silent: true);
            Start();
        }
        else
        {
            StateChanged?.Invoke(GetSnapshot());
        }
    }

    public void ApplyPreset(string presetId)
    {
        bool restartNeeded;
        lock (_stateLock)
        {
            var preset = _settings.Presets.FirstOrDefault(p => p.Id == presetId);
            if (preset == null) return;

            if (!string.IsNullOrWhiteSpace(preset.OutputADeviceId))
                _settings.OutputA.DeviceId = preset.OutputADeviceId;
            if (!string.IsNullOrWhiteSpace(preset.OutputBDeviceId))
                _settings.OutputB.DeviceId = preset.OutputBDeviceId;

            _settings.OutputA.VolumePercent = preset.OutputAVolume;
            _settings.OutputB.VolumePercent = preset.OutputBVolume;
            _settings.OutputA.DelayMs = preset.OutputADelayMs;
            _settings.OutputB.DelayMs = preset.OutputBDelayMs;

            _pipelineA?.SetVolumePercent(preset.OutputAVolume);
            _pipelineB?.SetVolumePercent(preset.OutputBVolume);
            _pipelineA?.SetDelayMs(preset.OutputADelayMs);
            _pipelineB?.SetDelayMs(preset.OutputBDelayMs);

            _settingsService.SaveSettings(_settings);
            restartNeeded = _isRunning;
        }

        if (restartNeeded)
        {
            Stop(silent: true);
            Start();
        }
        else
        {
            StateChanged?.Invoke(GetSnapshot());
        }
        RaiseToast("success", "پروفایل اعمال شد", null);
    }

    public void SaveCurrentAsPreset(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        lock (_stateLock)
        {
            _settings.Presets.Add(new AudioPreset
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name.Trim(),
                OutputADeviceId = _settings.OutputA.DeviceId,
                OutputBDeviceId = _settings.OutputB.DeviceId,
                OutputAVolume = _settings.OutputA.VolumePercent,
                OutputBVolume = _settings.OutputB.VolumePercent,
                OutputADelayMs = _settings.OutputA.DelayMs,
                OutputBDelayMs = _settings.OutputB.DelayMs,
                IsBuiltIn = false
            });
            _settingsService.SaveSettings(_settings);
        }
        StateChanged?.Invoke(GetSnapshot());
        RaiseToast("success", "پروفایل ذخیره شد", name.Trim());
    }

    public void DeletePreset(string presetId)
    {
        lock (_stateLock)
        {
            _settings.Presets.RemoveAll(p => p.Id == presetId && !p.IsBuiltIn);
            _settingsService.SaveSettings(_settings);
        }
        StateChanged?.Invoke(GetSnapshot());
    }

    public (bool Ok, string? Error) RestorePendingDefaultDevice()
    {
        var recovery = _settingsService.LoadRecoveryState();
        if (recovery == null || string.IsNullOrWhiteSpace(recovery.PreviousDefaultDeviceId))
        {
            _settingsService.ClearRecoveryState();
            StateChanged?.Invoke(GetSnapshot());
            return (true, null);
        }

        bool ok = _policyConfig.TrySetDefaultPlaybackDevice(recovery.PreviousDefaultDeviceId, out string? error);
        if (ok)
        {
            _settingsService.ClearRecoveryState();
            StateChanged?.Invoke(GetSnapshot());
            RaiseToast("success", "خروجی پیش‌فرض ویندوز بازیابی شد", recovery.PreviousDefaultDeviceName);
            return (true, null);
        }

        return (false, error ?? "بازیابی دستگاه پیش‌فرض با خطا مواجه شد.");
    }

    private void StartVirtualHubLocked(AudioDeviceInfo virtualHub, IReadOnlyList<AudioDeviceInfo> devices)
    {
        string? prevDefaultId = _deviceManager.GetDefaultPlaybackDeviceId(out string? prevDefaultName);
        if (!string.IsNullOrWhiteSpace(prevDefaultId) &&
            !string.Equals(prevDefaultId, virtualHub.Id, StringComparison.OrdinalIgnoreCase))
        {
            _previousDefaultDeviceId = prevDefaultId;
            _settingsService.SaveRecoveryState(new RecoveryState
            {
                PreviousDefaultDeviceId = prevDefaultId,
                PreviousDefaultDeviceName = prevDefaultName ?? "دستگاه قبلی",
                VirtualDeviceId = virtualHub.Id,
                SavedAtUtc = DateTimeOffset.UtcNow
            });
        }

        if (!_policyConfig.TrySetDefaultPlaybackDevice(virtualHub.Id, out string? policyError))
        {
            throw new InvalidOperationException($"تغییر خروجی پیش‌فرض ویندوز ممکن نشد: {policyError}");
        }

        _activeVirtualDeviceId = virtualHub.Id;

        if (!virtualHub.UseLoopbackCapture && !string.IsNullOrWhiteSpace(virtualHub.PairedCaptureDeviceId))
        {
            var capDev = _deviceManager.TryGetDeviceById(virtualHub.PairedCaptureDeviceId)
                ?? throw new InvalidOperationException("دستگاه ورودی درایور مجازی در دسترس نیست.");
            _captureDevice = capDev;
            var cap = new WasapiCapture(capDev);
            _captureFormat = cap.WaveFormat;
            _capture = cap;
        }
        else
        {
            var hubRenderDev = _deviceManager.TryGetDeviceById(virtualHub.Id)
                ?? throw new InvalidOperationException("دستگاه مجازی در دسترس نیست.");
            _captureDevice = hubRenderDev;
            var cap = new WasapiLoopbackCapture(hubRenderDev);
            _captureFormat = cap.WaveFormat;
            _capture = cap;
        }

        _captureSampleRate = _captureFormat.SampleRate;

        string idA = _settings.OutputA.DeviceId!;
        string idB = _settings.OutputB.DeviceId!;
        var infoA = devices.FirstOrDefault(d => string.Equals(d.Id, idA, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("دستگاه خروجی اول یافت نشد.");
        var infoB = devices.FirstOrDefault(d => string.Equals(d.Id, idB, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("دستگاه خروجی دوم یافت نشد.");

        _pipelineA = new OutputPipeline(
            () => _deviceManager.TryGetDeviceById(idA),
            infoA.Id, infoA.Name, infoA.IsBluetooth,
            _captureSampleRate, _settings.BufferMs,
            _settings.OutputA.VolumePercent, _settings.OutputA.Muted, _settings.OutputA.DelayMs,
            _syncGenerator, isChannelA: true);

        _pipelineB = new OutputPipeline(
            () => _deviceManager.TryGetDeviceById(idB),
            infoB.Id, infoB.Name, infoB.IsBluetooth,
            _captureSampleRate, _settings.BufferMs,
            _settings.OutputB.VolumePercent, _settings.OutputB.Muted, _settings.OutputB.DelayMs,
            _syncGenerator, isChannelA: false);

        _stateA = ChannelConnectionState.Connected;
        _stateB = ChannelConnectionState.Connected;
        _expectingReconnectA = false;
        _expectingReconnectB = false;

        _capture.DataAvailable += OnCaptureDataAvailable;
        _capture.RecordingStopped += OnCaptureStopped;

        _pipelineA.Start();
        _pipelineB.Start();
        _capture.StartRecording();
    }

    private void StartLoopbackMirrorLocked(IReadOnlyList<AudioDeviceInfo> devices)
    {
        string idA = _settings.OutputA.DeviceId!;
        string idB = _settings.OutputB.DeviceId!;
        var infoA = devices.FirstOrDefault(d => string.Equals(d.Id, idA, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("دستگاه خروجی اول یافت نشد.");
        var infoB = devices.FirstOrDefault(d => string.Equals(d.Id, idB, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("دستگاه خروجی دوم یافت نشد.");

        // Ensure Output A is Windows default playback so system audio actually routes into Output A for Loopback capture
        string? prevDefaultId = _deviceManager.GetDefaultPlaybackDeviceId(out string? prevDefaultName);
        if (!string.IsNullOrWhiteSpace(prevDefaultId) &&
            !string.Equals(prevDefaultId, idA, StringComparison.OrdinalIgnoreCase))
        {
            _previousDefaultDeviceId = prevDefaultId;
            _settingsService.SaveRecoveryState(new RecoveryState
            {
                PreviousDefaultDeviceId = prevDefaultId,
                PreviousDefaultDeviceName = prevDefaultName ?? "دستگاه قبلی",
                VirtualDeviceId = idA,
                SavedAtUtc = DateTimeOffset.UtcNow
            });
            _policyConfig.TrySetDefaultPlaybackDevice(idA, out _);
        }

        var devACapture = _deviceManager.TryGetDeviceById(idA)
            ?? throw new InvalidOperationException($"دستگاه خروجی اول «{infoA.Name}» یافت نشد.");

        _captureDevice = devACapture;
        _mirrorEndpointA = _deviceManager.TryGetDeviceById(idA);

        var loopback = new WasapiLoopbackCapture(devACapture);
        _captureFormat = loopback.WaveFormat;
        _captureSampleRate = _captureFormat.SampleRate;
        _capture = loopback;

        _pipelineB = new OutputPipeline(
            () => _deviceManager.TryGetDeviceById(idB),
            infoB.Id, infoB.Name, infoB.IsBluetooth,
            _captureSampleRate, _settings.BufferMs,
            _settings.OutputB.VolumePercent, _settings.OutputB.Muted, _settings.OutputB.DelayMs,
            _syncGenerator, isChannelA: false);

        _stateA = ChannelConnectionState.Connected;
        _stateB = ChannelConnectionState.Connected;
        _expectingReconnectA = false;
        _expectingReconnectB = false;

        _capture.DataAvailable += OnCaptureDataAvailable;
        _capture.RecordingStopped += OnCaptureStopped;

        _pipelineB.Start();
        _capture.StartRecording();
    }

    private void OnCaptureDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0 || _captureFormat == null)
            return;

        int floatCount = NormalizeToStereoFloat(e.Buffer.AsSpan(0, e.BytesRecorded), _captureFormat, ref _normScratch);
        if (floatCount <= 0)
            return;

        var stereoSpan = _normScratch.AsSpan(0, floatCount);
        _pipelineA?.EnqueueStereoFloat(stereoSpan);
        _pipelineB?.EnqueueStereoFloat(stereoSpan);
    }

    private void OnCaptureStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception != null)
        {
            RaiseToast("warning", "وقفه در دریافت صدای سیستم", e.Exception.Message);
        }
    }

    private void OnDevicesChanged()
    {
        var devices = _deviceManager.EnumeratePlaybackDevices();
        var pendingToasts = new List<(string Kind, string Title, string? Detail)>();

        lock (_stateLock)
        {
            if (_isRunning)
            {
                bool hasA = devices.Any(d => string.Equals(d.Id, _settings.OutputA.DeviceId, StringComparison.OrdinalIgnoreCase));
                bool hasB = devices.Any(d => string.Equals(d.Id, _settings.OutputB.DeviceId, StringComparison.OrdinalIgnoreCase));

                if (!hasA && _stateA == ChannelConnectionState.Connected)
                {
                    _stateA = ChannelConnectionState.Reconnecting;
                    _expectingReconnectA = true;
                    _pipelineA?.Dispose();
                    _pipelineA = null;
                    pendingToasts.Add(("warning", "خروجی اول قطع شد", "در انتظار اتصال مجدد دستگاه؛ خروجی دوم همچنان فعال است."));
                }
                else if (hasA && _expectingReconnectA)
                {
                    TryReconnectChannelLocked(isChannelA: true, devices, pendingToasts);
                }

                if (!hasB && _stateB == ChannelConnectionState.Connected)
                {
                    _stateB = ChannelConnectionState.Reconnecting;
                    _expectingReconnectB = true;
                    _pipelineB?.Dispose();
                    _pipelineB = null;
                    pendingToasts.Add(("warning", "خروجی دوم قطع شد", "در انتظار اتصال مجدد دستگاه؛ خروجی اول همچنان فعال است."));
                }
                else if (hasB && _expectingReconnectB)
                {
                    TryReconnectChannelLocked(isChannelA: false, devices, pendingToasts);
                }
            }
            else
            {
                if (EnsureInitialDeviceSelections(devices))
                {
                    _settingsService.SaveSettings(_settings);
                }
            }
        }

        foreach (var t in pendingToasts)
        {
            RaiseToast(t.Kind, t.Title, t.Detail);
        }
        StateChanged?.Invoke(GetSnapshot());
    }

    private void TryReconnectChannelLocked(bool isChannelA, IReadOnlyList<AudioDeviceInfo> devices, List<(string Kind, string Title, string? Detail)> pendingToasts)
    {
        try
        {
            string? id = isChannelA ? _settings.OutputA.DeviceId : _settings.OutputB.DeviceId;
            if (string.IsNullOrWhiteSpace(id)) return;
            var info = devices.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));
            if (info == null) return;

            if (isChannelA)
            {
                if (_activeMode == RoutingMode.VirtualHub)
                {
                    _pipelineA = new OutputPipeline(
                        () => _deviceManager.TryGetDeviceById(id),
                        info.Id, info.Name, info.IsBluetooth,
                        _captureSampleRate, _settings.BufferMs,
                        _settings.OutputA.VolumePercent, _settings.OutputA.Muted, _settings.OutputA.DelayMs,
                        _syncGenerator, isChannelA: true);
                    _pipelineA.Start();
                }
                else
                {
                    var dev = _deviceManager.TryGetDeviceById(id);
                    if (dev == null) return;
                    _mirrorEndpointA?.Dispose();
                    _mirrorEndpointA = dev;
                }
                _stateA = ChannelConnectionState.Connected;
                _expectingReconnectA = false;
                pendingToasts.Add(("success", "خروجی اول دوباره متصل شد", info.Name));
            }
            else
            {
                _pipelineB = new OutputPipeline(
                    () => _deviceManager.TryGetDeviceById(id),
                    info.Id, info.Name, info.IsBluetooth,
                    _captureSampleRate, _settings.BufferMs,
                    _settings.OutputB.VolumePercent, _settings.OutputB.Muted, _settings.OutputB.DelayMs,
                    _syncGenerator, isChannelA: false);
                _pipelineB.Start();
                _stateB = ChannelConnectionState.Connected;
                _expectingReconnectB = false;
                pendingToasts.Add(("success", "خروجی دوم دوباره متصل شد", info.Name));
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("TryReconnectChannelLocked failed", ex);
        }
    }

    private void CleanupPlaybackLocked(bool restoreDefaultDevice)
    {
        _isRunning = false;

        if (_capture != null)
        {
            _capture.DataAvailable -= OnCaptureDataAvailable;
            _capture.RecordingStopped -= OnCaptureStopped;
            try { _capture.StopRecording(); } catch { }
            try { _capture.Dispose(); } catch { }
            _capture = null;
        }

        try { _captureDevice?.Dispose(); } catch { }
        _captureDevice = null;

        _pipelineA?.Dispose();
        _pipelineA = null;
        _pipelineB?.Dispose();
        _pipelineB = null;

        try { _mirrorEndpointA?.Dispose(); } catch { }
        _mirrorEndpointA = null;

        _stateA = ChannelConnectionState.Idle;
        _stateB = ChannelConnectionState.Idle;
        _expectingReconnectA = false;
        _expectingReconnectB = false;

        if (restoreDefaultDevice)
        {
            string? restoreId = _previousDefaultDeviceId ?? _settingsService.LoadRecoveryState()?.PreviousDefaultDeviceId;
            if (!string.IsNullOrWhiteSpace(restoreId))
            {
                _policyConfig.TrySetDefaultPlaybackDevice(restoreId, out _);
            }
            _previousDefaultDeviceId = null;
            _activeVirtualDeviceId = null;
            _settingsService.ClearRecoveryState();
        }
    }

    internal static (string? OutputA, string? OutputB, bool Changed) SanitizePhysicalSelections(
        string? currentA,
        string? currentB,
        IReadOnlyList<AudioDeviceInfo> devices)
    {
        var physical = devices.Where(d => !d.IsVirtual).ToList();

        string? nextA = physical.Any(d => string.Equals(d.Id, currentA, StringComparison.OrdinalIgnoreCase))
            ? currentA
            : (physical.FirstOrDefault(d => d.IsDefault)?.Id ?? physical.FirstOrDefault()?.Id);

        string? nextB = physical.Any(d =>
                string.Equals(d.Id, currentB, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(d.Id, nextA, StringComparison.OrdinalIgnoreCase))
            ? currentB
            : physical.FirstOrDefault(d => !string.Equals(d.Id, nextA, StringComparison.OrdinalIgnoreCase))?.Id;

        bool changed = !string.Equals(currentA, nextA, StringComparison.OrdinalIgnoreCase) ||
                       !string.Equals(currentB, nextB, StringComparison.OrdinalIgnoreCase);

        return (nextA, nextB, changed);
    }

    private bool EnsureInitialDeviceSelections(List<AudioDeviceInfo>? cachedDevices = null)
    {
        var devices = cachedDevices ?? _deviceManager.EnumeratePlaybackDevices();
        var (nextA, nextB, changed) = SanitizePhysicalSelections(_settings.OutputA.DeviceId, _settings.OutputB.DeviceId, devices);

        _settings.OutputA.DeviceId = nextA;
        _settings.OutputB.DeviceId = nextB;

        var validHubs = devices.Where(d => d.IsVirtualHubCandidate).ToList();
        string? resolvedHubId = validHubs.FirstOrDefault(d => d.IsVbCable)?.Id ?? validHubs.FirstOrDefault()?.Id;
        if (string.IsNullOrWhiteSpace(_settings.VirtualDeviceId) ||
            !validHubs.Any(d => string.Equals(d.Id, _settings.VirtualDeviceId, StringComparison.OrdinalIgnoreCase)))
        {
            if (!string.Equals(_settings.VirtualDeviceId, resolvedHubId, StringComparison.OrdinalIgnoreCase))
            {
                _settings.VirtualDeviceId = resolvedHubId;
                changed = true;
            }
        }

        return changed;
    }

    private AudioDeviceInfo? ResolveVirtualHubDevice(List<AudioDeviceInfo> devices)
    {
        var validHubs = devices.Where(d => d.IsVirtualHubCandidate).ToList();
        if (!string.IsNullOrWhiteSpace(_settings.VirtualDeviceId))
        {
            var chosen = validHubs.FirstOrDefault(d =>
                string.Equals(d.Id, _settings.VirtualDeviceId, StringComparison.OrdinalIgnoreCase));
            if (chosen != null) return chosen;
        }

        return validHubs.FirstOrDefault(d => d.IsVbCable)
            ?? validHubs.FirstOrDefault();
    }

    /// <summary>
    /// Normalizes arbitrary WASAPI WaveFormat (including WaveFormatExtensible IEEE_FLOAT/PCM, mono/stereo/5.1/7.1)
    /// into interleaved stereo IEEE float samples.
    /// </summary>
    public static int NormalizeToStereoFloat(ReadOnlySpan<byte> rawBytes, WaveFormat format, ref float[] dest)
    {
        bool isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat;
        bool isPcm = format.Encoding == WaveFormatEncoding.Pcm;

        if (format.Encoding == WaveFormatEncoding.Extensible && format is WaveFormatExtensible ext)
        {
            isFloat = ext.SubFormat == SubtypeIeeeFloat;
            isPcm = ext.SubFormat == SubtypePcm;
        }

        int channels = Math.Max(1, format.Channels);
        int bytesPerSample = Math.Max(1, format.BitsPerSample / 8);
        int frameByteStride = channels * bytesPerSample;
        int frames = rawBytes.Length / frameByteStride;
        if (frames <= 0)
            return 0;

        int neededFloats = frames * 2;
        if (dest.Length < neededFloats)
        {
            dest = new float[neededFloats];
        }

        for (int f = 0; f < frames; f++)
        {
            int frameOffset = f * frameByteStride;
            float left;
            float right;

            if (channels == 1)
            {
                left = ReadNormalizedSample(rawBytes.Slice(frameOffset, bytesPerSample), isFloat, isPcm, format.BitsPerSample);
                right = left;
            }
            else if (channels == 2)
            {
                left = ReadNormalizedSample(rawBytes.Slice(frameOffset, bytesPerSample), isFloat, isPcm, format.BitsPerSample);
                right = ReadNormalizedSample(rawBytes.Slice(frameOffset + bytesPerSample, bytesPerSample), isFloat, isPcm, format.BitsPerSample);
            }
            else
            {
                // Multi-channel downmix (FL, FR, C, LFE, SL, SR...)
                float fl = ReadNormalizedSample(rawBytes.Slice(frameOffset, bytesPerSample), isFloat, isPcm, format.BitsPerSample);
                float fr = ReadNormalizedSample(rawBytes.Slice(frameOffset + bytesPerSample, bytesPerSample), isFloat, isPcm, format.BitsPerSample);
                float fc = channels >= 3
                    ? ReadNormalizedSample(rawBytes.Slice(frameOffset + 2 * bytesPerSample, bytesPerSample), isFloat, isPcm, format.BitsPerSample)
                    : 0f;
                left = Math.Clamp(fl + 0.707f * fc, -1f, 1f);
                right = Math.Clamp(fr + 0.707f * fc, -1f, 1f);
            }

            dest[f * 2] = left;
            dest[f * 2 + 1] = right;
        }

        return neededFloats;
    }

    private static float ReadNormalizedSample(ReadOnlySpan<byte> sampleBytes, bool isFloat, bool isPcm, int bitsPerSample)
    {
        if (isFloat && bitsPerSample == 32)
        {
            return MemoryMarshal.Read<float>(sampleBytes);
        }

        if (isPcm)
        {
            if (bitsPerSample == 16)
            {
                short s = MemoryMarshal.Read<short>(sampleBytes);
                return s / 32768f;
            }
            if (bitsPerSample == 24)
            {
                int val = sampleBytes[0] | (sampleBytes[1] << 8) | ((sbyte)sampleBytes[2] << 16);
                return val / 8388608f;
            }
            if (bitsPerSample == 32)
            {
                int val = MemoryMarshal.Read<int>(sampleBytes);
                return val / 2147483648f;
            }
        }

        return 0f;
    }

    private void RaiseToast(string kind, string title, string? detail)
    {
        ToastRaised?.Invoke(new ToastMessage
        {
            Kind = kind,
            Title = title,
            Detail = detail
        });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _deviceManager.DevicesChanged -= OnDevicesChanged;
        Stop(silent: true);
        _settingsService.FlushPendingSaves();
    }

    private sealed class RawArraySampleProvider : ISampleProvider, IDisposable
    {
        private readonly float[] _data;
        private int _pos;

        public WaveFormat WaveFormat { get; }

        public RawArraySampleProvider(float[] data, int sampleRate)
        {
            _data = data;
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2);
        }

        public int Read(float[] buffer, int offset, int count)
        {
            int remaining = _data.Length - _pos;
            int toCopy = Math.Min(remaining, count);
            if (toCopy > 0)
            {
                Array.Copy(_data, _pos, buffer, offset, toCopy);
                _pos += toCopy;
            }
            if (toCopy < count)
            {
                Array.Clear(buffer, offset + toCopy, count - toCopy);
            }
            return count;
        }

        public void Dispose() { }
    }
}
