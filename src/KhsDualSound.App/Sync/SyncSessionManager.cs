using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using InTheHand.Net;
using InTheHand.Net.Sockets;
using KhsDualSound.App.Audio;
using KhsDualSound.App.Models;
using KhsDualSound.App.Services;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace KhsDualSound.App.Sync;

public sealed class SyncSessionManager : IDisposable
{
    private readonly SettingsService _settingsService;
    private readonly DeviceManager _deviceManager;
    private readonly RadarDiscoveryService _radar;
    private readonly object _lock = new();

    private AppSettings _settings;
    private SyncRole _role = SyncRole.Idle;
    private SyncContentMode _contentMode = SyncContentMode.Track;
    private SyncTransportMode _transport = SyncTransportMode.Wifi;

    // Host state
    private CancellationTokenSource? _sessionCts;
    private TcpListener? _controlTcpListener;
    private TcpListener? _httpTrackListener;
    private BluetoothListener? _btListener;
    private UdpClient? _hostUdpSender;
    private readonly ConcurrentDictionary<string, HostGuestConnection> _guests = new(StringComparer.OrdinalIgnoreCase);

    private string? _hostTrackPath;
    private SyncTrackInfo? _currentTrack;
    private bool _isPlaying;
    private long _anchorPositionMs;
    private long _anchorServerTimeMs;

    private AudioFileReader? _hostTrackReader;
    private IWavePlayer? _hostPlayer;
    private WasapiLoopbackCapture? _liveCapture;
    private WaveFormat? _liveCaptureFormat;
    private float[] _liveNormScratch = new float[8192];
    private readonly List<float> _liveAccum = new(2048);
    private uint _liveSeq;
    private readonly PacketDelayLine _hostLiveDelayLine = new();

    // Guest state
    private TcpClient? _guestTcpClient;
    private BluetoothClient? _guestBtClient;
    private StreamWriter? _guestWriter;
    private UdpClient? _guestUdpReceiver;
    private string? _connectedHostName;
    private string? _connectedHostPlatform;
    private string? _connectedHostTransport;
    private int _guestRttMs;
    private long _clockOffsetMs;
    private string? _guestDownloadedTrackPath;
    private FileStream? _btTrackWriteStream;
    private string? _btTrackReceivingId;
    private AudioFileReader? _guestTrackReader;
    private IWavePlayer? _guestPlayer;
    private BufferedWaveProvider? _guestLiveBuffer;
    private readonly PacketDelayLine _guestLiveDelayLine = new();
    private VolumeSampleProviderWrapper? _guestVolumeWrapper;
    private int _guestVolumePercent = 100;
    private bool _guestMuted;
    private CancellationTokenSource? _scheduledPlayCts;
    private readonly ClockSyncTracker _clockSyncTracker = new();
    private readonly ConcurrentDictionary<int, long> _pendingPings = new();
    private int _pingSeq;

    private bool _disposed;

    public event Action<SyncSnapshot>? SyncStateChanged;
    public event Action<ToastMessage>? ToastRaised;

    public SyncSessionManager(SettingsService settingsService, DeviceManager deviceManager)
    {
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _deviceManager = deviceManager ?? throw new ArgumentNullException(nameof(deviceManager));

        _settings = _settingsService.LoadSettings();
        bool changed = false;

        if (string.IsNullOrWhiteSpace(_settings.DeviceId))
        {
            _settings.DeviceId = Guid.NewGuid().ToString("N");
            changed = true;
        }
        if (string.IsNullOrWhiteSpace(_settings.DeviceName))
        {
            _settings.DeviceName = DeviceAliasGenerator.Generate(_settings.DeviceId);
            changed = true;
        }
        if (!Enum.TryParse<SyncTransportMode>(_settings.SyncTransport, true, out _transport))
        {
            _transport = SyncTransportMode.Wifi;
            _settings.SyncTransport = "wifi";
            changed = true;
        }
        if (changed) _settingsService.SaveSettings(_settings);

        _hostLiveDelayLine.DelayMs = Math.Max(0, _settings.SyncOffsetMs);
        _guestLiveDelayLine.DelayMs = Math.Max(0, _settings.SyncOffsetMs);

        _radar = new RadarDiscoveryService(_settings.DeviceId, BuildSelfBeacon);
        _radar.PeersChanged += () => SyncStateChanged?.Invoke(GetSnapshot());
        _radar.Start();
        _radar.SetBluetoothScanActive(_transport == SyncTransportMode.Bluetooth);
    }

    public SyncSnapshot GetSnapshot()
    {
        lock (_lock)
        {
            long posMs = ComputeCurrentPositionMsLocked();
            return new SyncSnapshot
            {
                DeviceId = _settings.DeviceId!,
                DeviceName = _settings.DeviceName!,
                Transport = _transport,
                Role = _role,
                ContentMode = _contentMode,
                IsPlaying = _isPlaying,
                PositionMs = posMs,
                SyncOffsetMs = _settings.SyncOffsetMs,
                GuestVolumePercent = _guestVolumePercent,
                GuestMuted = _guestMuted,
                RttMs = _guestRttMs,
                ClockOffsetMs = _clockOffsetMs,
                BluetoothAvailable = _radar.IsBluetoothSupported,
                LocalIps = RadarDiscoveryService.GetLocalIpv4Addresses(),
                CurrentTrack = _currentTrack,
                ConnectedHostName = _connectedHostName,
                ConnectedHostPlatform = _connectedHostPlatform,
                ConnectedHostTransport = _connectedHostTransport,
                RadarPeers = _radar.GetActivePeers(),
                Guests = _guests.Values.Select(g => new ConnectedGuestInfo
                {
                    DeviceId = g.DeviceId,
                    Name = g.Name,
                    Platform = g.Platform,
                    Transport = g.Transport,
                    RttMs = g.RttMs
                }).ToList()
            };
        }
    }

    public void RefreshRadar()
    {
        _radar.TriggerImmediateRefresh();
        SyncStateChanged?.Invoke(GetSnapshot());
    }

    public void SetDeviceName(string newName)
    {
        string trimmed = (newName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
            throw new InvalidOperationException("نام دستگاه نمی‌تواند خالی باشد.");
        if (trimmed.Length > 36)
            trimmed = trimmed[..36];

        lock (_lock)
        {
            _settings.DeviceName = trimmed;
            _settingsService.SaveSettings(_settings);

            var msg = new SyncControlMessage
            {
                Type = "rename",
                DeviceId = _settings.DeviceId,
                Name = trimmed
            };
            if (_role == SyncRole.Guest)
            {
                SendGuestMessageSafe(msg);
            }
            else if (_role == SyncRole.Host)
            {
                BroadcastToGuests(msg);
            }
        }

        _radar.TriggerImmediateRefresh();
        SyncStateChanged?.Invoke(GetSnapshot());
    }

    public void SetTransport(SyncTransportMode transport)
    {
        lock (_lock)
        {
            _transport = transport;
            _settings.SyncTransport = transport == SyncTransportMode.Bluetooth ? "bluetooth" : "wifi";
            _settingsService.SaveSettings(_settings);
        }

        _radar.SetBluetoothScanActive(transport == SyncTransportMode.Bluetooth);
        SyncStateChanged?.Invoke(GetSnapshot());
    }

    public void StartHost(SyncContentMode contentMode)
    {
        StopSession(silent: true);

        lock (_lock)
        {
            _contentMode = contentMode;
            _isPlaying = false;
            _anchorPositionMs = 0;
            _hostLiveDelayLine.Clear();
            _hostLiveDelayLine.DelayMs = Math.Max(0, _settings.SyncOffsetMs);
            _sessionCts = new CancellationTokenSource();
            var token = _sessionCts.Token;

            _controlTcpListener = new TcpListener(IPAddress.Any, SyncProtocol.ControlTcpPort);
            _controlTcpListener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _controlTcpListener.Start();

            _httpTrackListener = new TcpListener(IPAddress.Any, SyncProtocol.TrackHttpPort);
            _httpTrackListener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _httpTrackListener.Start();

            _hostUdpSender = new UdpClient();

            _ = Task.Run(() => AcceptTcpGuestsLoopAsync(token), token);
            _ = Task.Run(() => ServeHttpTrackLoopAsync(token), token);

            if (_radar.IsBluetoothSupported)
            {
                try
                {
                    _btListener = new BluetoothListener(SyncProtocol.BluetoothServiceUuid);
                    _btListener.Start();
                    _ = Task.Run(() => AcceptBluetoothGuestsLoopAsync(token), token);
                }
                catch (Exception ex)
                {
                    AppLogger.Error("BluetoothListener start failed", ex);
                }
            }

            if (contentMode == SyncContentMode.LiveSystemAudio)
            {
                StartLiveSystemCaptureLocked();
            }

            // Publish Host role only after TCP/HTTP sockets are bound and listening
            _role = SyncRole.Host;
        }

        _radar.TriggerImmediateRefresh();
        SyncStateChanged?.Invoke(GetSnapshot());
        RaiseToast("success", "حالت میزبانی فعال شد",
            contentMode == SyncContentMode.LiveSystemAudio
                ? "صدای سیستم ویندوز به صورت زنده برای دستگاه‌های متصل پخش می‌شود."
                : "فایل آهنگ خود را انتخاب کنید تا همزمان روی همه دستگاه‌ها پخش شود.");
    }

    public void SetHostTrackFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            throw new InvalidOperationException("فایل صوتی یافت نشد.");

        StopHostTrackPlaybackOnly();

        long durationMs = 0;
        long sizeBytes = new FileInfo(filePath).Length;
        using (var probe = new AudioFileReader(filePath))
        {
            durationMs = (long)probe.TotalTime.TotalMilliseconds;
        }

        string ext = Path.GetExtension(filePath).ToLowerInvariant();
        string mime = ext switch
        {
            ".wav" => "audio/wav",
            ".flac" => "audio/flac",
            ".m4a" or ".aac" => "audio/mp4",
            ".ogg" => "audio/ogg",
            _ => "audio/mpeg"
        };

        var trackInfo = new SyncTrackInfo
        {
            Id = Guid.NewGuid().ToString("N")[..12],
            Title = Path.GetFileNameWithoutExtension(filePath),
            DurationMs = durationMs,
            SizeBytes = sizeBytes,
            Mime = mime,
            HttpPath = "/track"
        };

        List<HostGuestConnection> btGuests;
        lock (_lock)
        {
            if (_role != SyncRole.Host)
            {
                StartHost(SyncContentMode.Track);
            }
            _contentMode = SyncContentMode.Track;
            StopLiveCaptureLocked();

            _hostTrackPath = filePath;
            _currentTrack = trackInfo;
            _isPlaying = false;
            _anchorPositionMs = 0;

            BroadcastToGuests(new SyncControlMessage
            {
                Type = "track_meta",
                Track = trackInfo
            });

            btGuests = _guests.Values.Where(g => g.Transport == "bluetooth").ToList();
        }

        // Push track chunks to any Bluetooth-only guests in background
        foreach (var g in btGuests)
        {
            _ = Task.Run(() => StreamTrackChunksToBluetoothGuestAsync(g, trackInfo.Id, filePath));
        }

        _radar.TriggerImmediateRefresh();
        SyncStateChanged?.Invoke(GetSnapshot());
        RaiseToast("success", "آهنگ آماده پخش همزمان است", trackInfo.Title);
    }

    public void HostPlayOrResume()
    {
        lock (_lock)
        {
            if (_role != SyncRole.Host || _contentMode != SyncContentMode.Track || string.IsNullOrEmpty(_hostTrackPath))
                throw new InvalidOperationException("ابتدا یک فایل آهنگ انتخاب کنید.");

            long startAtServerMs = SyncProtocol.NowUnixMs() + 550;
            long posMs = _anchorPositionMs;
            _anchorServerTimeMs = startAtServerMs;
            _isPlaying = true;

            BroadcastToGuests(new SyncControlMessage
            {
                Type = "play_at",
                PositionMs = posMs,
                ServerTimeMs = startAtServerMs
            });

            ScheduleHostTrackPlay(posMs, startAtServerMs);
        }

        _radar.TriggerImmediateRefresh();
        SyncStateChanged?.Invoke(GetSnapshot());
    }

    public void HostPause()
    {
        lock (_lock)
        {
            if (_role != SyncRole.Host || !_isPlaying) return;
            long pos = ComputeCurrentPositionMsLocked();
            _anchorPositionMs = pos;
            _isPlaying = false;
            StopHostTrackPlaybackOnly();

            BroadcastToGuests(new SyncControlMessage
            {
                Type = "pause",
                PositionMs = pos
            });
        }

        _radar.TriggerImmediateRefresh();
        SyncStateChanged?.Invoke(GetSnapshot());
    }

    public void HostSeek(long positionMs)
    {
        lock (_lock)
        {
            if (_role != SyncRole.Host || _contentMode != SyncContentMode.Track || _currentTrack == null)
                return;

            long clamped = Math.Clamp(positionMs, 0, Math.Max(0, _currentTrack.DurationMs));
            _anchorPositionMs = clamped;

            if (_isPlaying)
            {
                long targetMs = SyncProtocol.NowUnixMs() + 450;
                _anchorServerTimeMs = targetMs;
                BroadcastToGuests(new SyncControlMessage
                {
                    Type = "seek_at",
                    PositionMs = clamped,
                    ServerTimeMs = targetMs
                });
                ScheduleHostTrackPlay(clamped, targetMs);
            }
            else
            {
                BroadcastToGuests(new SyncControlMessage
                {
                    Type = "pause",
                    PositionMs = clamped
                });
            }
        }
        SyncStateChanged?.Invoke(GetSnapshot());
    }

    public void TriggerSyncPulse()
    {
        long targetServerMs = SyncProtocol.NowUnixMs() + 450;
        lock (_lock)
        {
            if (_role == SyncRole.Host)
            {
                BroadcastToGuests(new SyncControlMessage
                {
                    Type = "sync_pulse",
                    ServerTimeMs = targetServerMs
                });
                ScheduleLocalSyncBeep(targetServerMs, clockOffsetMs: 0, syncOffsetMs: _settings.SyncOffsetMs);
            }
        }
        RaiseToast("info", "پالس همگام‌سازی ارسال شد", "در تمام دستگاه‌ها یک بوق کوتاه همزمان پخش می‌شود.");
    }

    public async Task JoinPeerAsync(RadarPeer peer)
    {
        if (peer == null) throw new ArgumentNullException(nameof(peer));

        if (string.Equals(peer.Transport, "bluetooth", StringComparison.OrdinalIgnoreCase))
        {
            await JoinBluetoothAsync(peer.Address, peer.Name).ConfigureAwait(false);
        }
        else
        {
            if (!string.Equals(peer.Role, "host", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"«{peer.Name}» هنوز حالت میزبانی را فعال نکرده است — ابتدا روی آن دستگاه میزبانی را شروع کنید.");
            }
            await JoinTcpAsync(peer.Address, peer.TcpPort > 0 ? peer.TcpPort : SyncProtocol.ControlTcpPort).ConfigureAwait(false);
        }
    }

    public Task JoinManualIpAsync(string ipAddress)
    {
        string clean = (ipAddress ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(clean))
            throw new InvalidOperationException("آدرس IP میزبان را وارد کنید.");
        return JoinTcpAsync(clean, SyncProtocol.ControlTcpPort);
    }

    private async Task JoinTcpAsync(string ip, int port)
    {
        StopSession(silent: true);

        TcpClient? tcp = null;
        for (int attempt = 1; attempt <= 3; attempt++)
        {
            var candidate = new TcpClient();
            try
            {
                using var timeoutCts = new CancellationTokenSource(3500);
                await candidate.ConnectAsync(ip, port, timeoutCts.Token).ConfigureAwait(false);
                tcp = candidate;
                break;
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionRefused)
            {
                candidate.Dispose();
                if (attempt < 3)
                {
                    await Task.Delay(350).ConfigureAwait(false);
                    continue;
                }
                throw new InvalidOperationException(
                    $"اتصال به {ip}:{port} رد شد. مطمئن شوید روی دستگاه میزبان حالت میزبانی فعال است و فایروال ویندوز پورت {port} را نبسته باشد.",
                    ex);
            }
            catch (OperationCanceledException ex)
            {
                candidate.Dispose();
                if (attempt < 3)
                {
                    await Task.Delay(300).ConfigureAwait(false);
                    continue;
                }
                throw new InvalidOperationException(
                    $"پاسخی از {ip}:{port} دریافت نشد (Timeout). مطمئن شوید هر دو دستگاه به یک وای‌فای یا هات‌اسپات متصل هستند.",
                    ex);
            }
            catch (SocketException ex)
            {
                candidate.Dispose();
                throw new InvalidOperationException($"خطای شبکه هنگام اتصال به {ip}: {ex.Message}", ex);
            }
        }

        if (tcp == null)
            throw new InvalidOperationException($"امکان برقراری اتصال با {ip}:{port} وجود ندارد.");

        tcp.NoDelay = true;

        var udpRecv = new UdpClient(0);
        int localUdpPort = ((IPEndPoint)udpRecv.Client.LocalEndPoint!).Port;

        StreamReader reader;
        StreamWriter writer;
        CancellationToken token;

        lock (_lock)
        {
            _clockSyncTracker.Reset();
            _guestLiveDelayLine.Clear();
            _guestLiveDelayLine.DelayMs = Math.Max(0, _settings.SyncOffsetMs);
            _role = SyncRole.Guest;
            _sessionCts = new CancellationTokenSource();
            token = _sessionCts.Token;
            _guestTcpClient = tcp;
            _guestUdpReceiver = udpRecv;
            _connectedHostTransport = "wifi";
            _connectedHostName = ip;

            var stream = tcp.GetStream();
            reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
            writer = new StreamWriter(stream, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
            _guestWriter = writer;
        }

        SendGuestMessageSafe(new SyncControlMessage
        {
            Type = "hello",
            DeviceId = _settings.DeviceId,
            Name = _settings.DeviceName,
            Platform = "windows",
            Transport = "wifi",
            UdpListenPort = localUdpPort
        });

        _ = Task.Run(() => GuestControlReadLoopAsync(reader, ip, token), token);
        _ = Task.Run(() => GuestUdpAudioLoopAsync(udpRecv, token), token);
        _ = Task.Run(() => GuestClockSyncLoopAsync(token), token);

        SyncStateChanged?.Invoke(GetSnapshot());
    }

    private async Task JoinBluetoothAsync(string macAddress, string peerName)
    {
        if (!_radar.IsBluetoothSupported)
            throw new InvalidOperationException("آداپتور بلوتوث روی این سیستم فعال نیست.");

        StopSession(silent: true);

        if (!BluetoothAddress.TryParse(macAddress, out var btAddr))
            throw new InvalidOperationException("آدرس بلوتوث معتبر نیست.");

        var btClient = new BluetoothClient();
        await Task.Run(() => btClient.Connect(btAddr, SyncProtocol.BluetoothServiceUuid)).ConfigureAwait(false);

        StreamReader reader;
        StreamWriter writer;
        CancellationToken token;

        lock (_lock)
        {
            _clockSyncTracker.Reset();
            _guestLiveDelayLine.Clear();
            _guestLiveDelayLine.DelayMs = Math.Max(0, _settings.SyncOffsetMs);
            _role = SyncRole.Guest;
            _sessionCts = new CancellationTokenSource();
            token = _sessionCts.Token;
            _guestBtClient = btClient;
            _connectedHostTransport = "bluetooth";
            _connectedHostName = peerName;

            var stream = btClient.GetStream();
            reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
            writer = new StreamWriter(stream, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
            _guestWriter = writer;
        }

        SendGuestMessageSafe(new SyncControlMessage
        {
            Type = "hello",
            DeviceId = _settings.DeviceId,
            Name = _settings.DeviceName,
            Platform = "windows",
            Transport = "bluetooth"
        });

        _ = Task.Run(() => GuestControlReadLoopAsync(reader, macAddress, token), token);
        _ = Task.Run(() => GuestClockSyncLoopAsync(token), token);

        SyncStateChanged?.Invoke(GetSnapshot());
    }

    public void SetSyncOffsetMs(int offsetMs)
    {
        int clamped = Math.Clamp(offsetMs, SyncProtocol.SyncOffsetMinMs, SyncProtocol.SyncOffsetMaxMs);
        int nonNegDelay = Math.Max(0, clamped);
        _hostLiveDelayLine.DelayMs = nonNegDelay;
        _guestLiveDelayLine.DelayMs = nonNegDelay;

        lock (_lock)
        {
            _settings.SyncOffsetMs = clamped;
            _settingsService.ScheduleSave(_settings);

            if (_role == SyncRole.Guest && _contentMode == SyncContentMode.LiveSystemAudio && clamped <= 0)
            {
                _guestLiveBuffer?.ClearBuffer();
            }

            if (_contentMode == SyncContentMode.Track && _isPlaying)
            {
                if (_role == SyncRole.Host && _hostTrackReader != null)
                {
                    long refPosMs = _anchorPositionMs + Math.Max(0, SyncProtocol.NowUnixMs() - _anchorServerTimeMs);
                    long totalMs = Math.Max(0, (long)_hostTrackReader.TotalTime.TotalMilliseconds);
                    long desiredMs = Math.Clamp(refPosMs - clamped, 0, totalMs);
                    _hostTrackReader.CurrentTime = TimeSpan.FromMilliseconds(desiredMs);
                }
                else if (_role == SyncRole.Guest && _guestTrackReader != null)
                {
                    long nowServerMs = SyncProtocol.NowUnixMs() + _clockOffsetMs;
                    long refPosMs = _anchorPositionMs + Math.Max(0, nowServerMs - _anchorServerTimeMs);
                    long totalMs = Math.Max(0, (long)_guestTrackReader.TotalTime.TotalMilliseconds);
                    long desiredMs = Math.Clamp(refPosMs - clamped, 0, totalMs);
                    _guestTrackReader.CurrentTime = TimeSpan.FromMilliseconds(desiredMs);
                }
            }
        }
        SyncStateChanged?.Invoke(GetSnapshot());
    }

    public void SetGuestVolume(int volumePercent)
    {
        int clamped = Math.Clamp(volumePercent, 0, 120);
        lock (_lock)
        {
            _guestVolumePercent = clamped;
            if (_guestVolumeWrapper != null)
                _guestVolumeWrapper.Volume = _guestMuted ? 0f : clamped / 100f;
        }
        SyncStateChanged?.Invoke(GetSnapshot());
    }

    public void SetGuestMuted(bool muted)
    {
        lock (_lock)
        {
            _guestMuted = muted;
            if (_guestVolumeWrapper != null)
                _guestVolumeWrapper.Volume = muted ? 0f : _guestVolumePercent / 100f;
        }
        SyncStateChanged?.Invoke(GetSnapshot());
    }

    public void StopSession(bool silent = false)
    {
        SyncRole prevRole;
        lock (_lock)
        {
            prevRole = _role;
            _role = SyncRole.Idle;
            _isPlaying = false;
            _anchorPositionMs = 0;
            _currentTrack = null;
            _hostTrackPath = null;
            _connectedHostName = null;
            _connectedHostPlatform = null;
            _connectedHostTransport = null;
            _guestRttMs = 0;
            _clockOffsetMs = 0;
            _clockSyncTracker.Reset();
            _hostLiveDelayLine.Clear();
            _guestLiveDelayLine.Clear();

            try { _scheduledPlayCts?.Cancel(); } catch { }
            _scheduledPlayCts?.Dispose();
            _scheduledPlayCts = null;

            try { _sessionCts?.Cancel(); } catch { }
            _sessionCts?.Dispose();
            _sessionCts = null;

            try { _controlTcpListener?.Stop(); } catch { }
            _controlTcpListener = null;

            try { _httpTrackListener?.Stop(); } catch { }
            _httpTrackListener = null;

            try { _btListener?.Stop(); } catch { }
            _btListener = null;

            try { _hostUdpSender?.Dispose(); } catch { }
            _hostUdpSender = null;

            foreach (var g in _guests.Values) g.Dispose();
            _guests.Clear();

            StopHostTrackPlaybackOnly();
            StopLiveCaptureLocked();
            StopGuestPlaybackLocked();

            try { _guestWriter?.Dispose(); } catch { }
            _guestWriter = null;
            try { _guestTcpClient?.Dispose(); } catch { }
            _guestTcpClient = null;
            try { _guestBtClient?.Dispose(); } catch { }
            _guestBtClient = null;
            try { _guestUdpReceiver?.Dispose(); } catch { }
            _guestUdpReceiver = null;
            try { _btTrackWriteStream?.Dispose(); } catch { }
            _btTrackWriteStream = null;
        }

        _radar.TriggerImmediateRefresh();
        if (prevRole != SyncRole.Idle)
        {
            SyncStateChanged?.Invoke(GetSnapshot());
            if (!silent)
                RaiseToast("info", "اتصال همگام‌سازی متوقف شد", null);
        }
    }

    // ── Host Loops ──────────────────────────────────────────────────────────

    private async Task AcceptTcpGuestsLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested && _controlTcpListener != null)
        {
            try
            {
                var client = await _controlTcpListener.AcceptTcpClientAsync(token).ConfigureAwait(false);
                client.NoDelay = true;
                var remoteIp = ((IPEndPoint)client.Client.RemoteEndPoint!).Address;
                _ = Task.Run(() => HandleHostGuestStreamAsync(client.GetStream(), client, null, remoteIp, "wifi", token), token);
            }
            catch (OperationCanceledException) { break; }
            catch { await Task.Delay(150, token).ConfigureAwait(false); }
        }
    }

    private async Task AcceptBluetoothGuestsLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested && _btListener != null)
        {
            try
            {
                var btClient = await Task.Run(() => _btListener.AcceptBluetoothClient(), token).ConfigureAwait(false);
                _ = Task.Run(() => HandleHostGuestStreamAsync(btClient.GetStream(), null, btClient, null, "bluetooth", token), token);
            }
            catch (OperationCanceledException) { break; }
            catch { await Task.Delay(300, token).ConfigureAwait(false); }
        }
    }

    private async Task HandleHostGuestStreamAsync(
        Stream stream,
        TcpClient? tcpClient,
        BluetoothClient? btClient,
        IPAddress? remoteIp,
        string transport,
        CancellationToken token)
    {
        string connKey = Guid.NewGuid().ToString("N");
        HostGuestConnection? conn = null;

        try
        {
            using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
            var writer = new StreamWriter(stream, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };

            conn = new HostGuestConnection(connKey, writer, tcpClient, btClient, remoteIp, transport);

            while (!token.IsCancellationRequested)
            {
                string? line = await reader.ReadLineAsync(token).ConfigureAwait(false);
                if (line == null) break;
                if (string.IsNullOrWhiteSpace(line)) continue;

                var msg = JsonSerializer.Deserialize<SyncControlMessage>(line, SyncProtocol.JsonOptions);
                if (msg == null) continue;

                if (msg.Type == "hello")
                {
                    conn.DeviceId = msg.DeviceId ?? connKey;
                    conn.Name = string.IsNullOrWhiteSpace(msg.Name) ? "دستگاه مهمان" : msg.Name;
                    conn.Platform = msg.Platform ?? "android";
                    conn.UdpPort = msg.UdpListenPort ?? SyncProtocol.LiveUdpPort;
                    _guests[connKey] = conn;

                    SyncControlMessage welcome;
                    SyncTrackInfo? trackToPush = null;
                    string? pathToPush = null;
                    lock (_lock)
                    {
                        welcome = new SyncControlMessage
                        {
                            Type = "welcome",
                            HostId = _settings.DeviceId,
                            HostName = _settings.DeviceName,
                            HostPlatform = "windows",
                            HttpPort = SyncProtocol.TrackHttpPort,
                            Mode = _contentMode == SyncContentMode.LiveSystemAudio ? "live" : "track",
                            Track = _currentTrack,
                            State = new SyncStatePayload
                            {
                                IsPlaying = _isPlaying,
                                PositionMs = ComputeCurrentPositionMsLocked(),
                                ServerTimeMs = SyncProtocol.NowUnixMs()
                            }
                        };
                        if (_contentMode == SyncContentMode.Track && _currentTrack != null && _hostTrackPath != null)
                        {
                            trackToPush = _currentTrack;
                            pathToPush = _hostTrackPath;
                        }
                    }

                    conn.Send(welcome);
                    if (_contentMode == SyncContentMode.LiveSystemAudio)
                    {
                        conn.Send(new SyncControlMessage
                        {
                            Type = "live_config",
                            SampleRate = SyncProtocol.LiveSampleRate,
                            Channels = SyncProtocol.LiveChannels,
                            FrameMs = SyncProtocol.LiveFrameMs
                        });
                    }
                    else if (transport == "bluetooth" && trackToPush != null && pathToPush != null)
                    {
                        _ = Task.Run(() => StreamTrackChunksToBluetoothGuestAsync(conn, trackToPush.Id, pathToPush), token);
                    }

                    SyncStateChanged?.Invoke(GetSnapshot());
                    RaiseToast("success", $"{conn.Name} متصل شد", transport == "bluetooth" ? "اتصال بلوتوث" : "اتصال وای‌فای");
                }
                else if (msg.Type == "ping")
                {
                    long t2 = SyncProtocol.NowUnixMs();
                    conn.Send(new SyncControlMessage
                    {
                        Type = "pong",
                        Seq = msg.Seq,
                        T1 = msg.T1,
                        T2 = t2,
                        T3 = SyncProtocol.NowUnixMs()
                    });
                }
                else if (msg.Type == "rename" && !string.IsNullOrWhiteSpace(msg.Name))
                {
                    conn.Name = msg.Name.Trim();
                    SyncStateChanged?.Invoke(GetSnapshot());
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            AppLogger.Error("Host guest stream error", ex);
        }
        finally
        {
            _guests.TryRemove(connKey, out _);
            conn?.Dispose();
            SyncStateChanged?.Invoke(GetSnapshot());
        }
    }

    private async Task ServeHttpTrackLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested && _httpTrackListener != null)
        {
            try
            {
                var client = await _httpTrackListener.AcceptTcpClientAsync(token).ConfigureAwait(false);
                _ = Task.Run(() => HandleHttpTrackRequestAsync(client, token), token);
            }
            catch (OperationCanceledException) { break; }
            catch { await Task.Delay(100, token).ConfigureAwait(false); }
        }
    }

    private async Task HandleHttpTrackRequestAsync(TcpClient client, CancellationToken token)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
                string? requestLine = await reader.ReadLineAsync(token).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(requestLine)) return;

                string? rangeHeader = null;
                while (true)
                {
                    string? header = await reader.ReadLineAsync(token).ConfigureAwait(false);
                    if (string.IsNullOrEmpty(header)) break;
                    if (header.StartsWith("Range:", StringComparison.OrdinalIgnoreCase))
                        rangeHeader = header["Range:".Length..].Trim();
                }

                string? filePath;
                string mime;
                lock (_lock)
                {
                    filePath = _hostTrackPath;
                    mime = _currentTrack?.Mime ?? "audio/mpeg";
                }

                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                {
                    byte[] notFound = Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(notFound, token).ConfigureAwait(false);
                    return;
                }

                var fi = new FileInfo(filePath);
                long total = fi.Length;
                long start = 0;
                long end = total - 1;
                bool isPartial = false;

                if (!string.IsNullOrEmpty(rangeHeader) && rangeHeader.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
                {
                    string[] parts = rangeHeader["bytes=".Length..].Split('-');
                    if (long.TryParse(parts[0], out long s)) start = Math.Clamp(s, 0, total - 1);
                    if (parts.Length > 1 && long.TryParse(parts[1], out long e)) end = Math.Clamp(e, start, total - 1);
                    isPartial = true;
                }

                long length = end - start + 1;
                var sb = new StringBuilder();
                sb.Append(isPartial ? "HTTP/1.1 206 Partial Content\r\n" : "HTTP/1.1 200 OK\r\n");
                sb.Append($"Content-Type: {mime}\r\n");
                sb.Append("Accept-Ranges: bytes\r\n");
                if (isPartial) sb.Append($"Content-Range: bytes {start}-{end}/{total}\r\n");
                sb.Append($"Content-Length: {length}\r\n");
                sb.Append("Connection: close\r\n\r\n");

                byte[] headerBytes = Encoding.ASCII.GetBytes(sb.ToString());
                await stream.WriteAsync(headerBytes, token).ConfigureAwait(false);

                await using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
                fs.Seek(start, SeekOrigin.Begin);
                byte[] buffer = new byte[65536];
                long remaining = length;
                while (remaining > 0 && !token.IsCancellationRequested)
                {
                    int toRead = (int)Math.Min(buffer.Length, remaining);
                    int read = await fs.ReadAsync(buffer.AsMemory(0, toRead), token).ConfigureAwait(false);
                    if (read <= 0) break;
                    await stream.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                    remaining -= read;
                }
            }
            catch
            {
            }
        }
    }

    private async Task StreamTrackChunksToBluetoothGuestAsync(HostGuestConnection guest, string trackId, string filePath)
    {
        try
        {
            byte[] buf = new byte[12288];
            await using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            long offset = 0;
            while (true)
            {
                int read = await fs.ReadAsync(buf).ConfigureAwait(false);
                bool eof = read < buf.Length;
                guest.Send(new SyncControlMessage
                {
                    Type = "track_chunk",
                    TrackId = trackId,
                    Offset = offset,
                    Eof = eof,
                    Data = read > 0 ? Convert.ToBase64String(buf, 0, read) : string.Empty
                });
                offset += read;
                if (eof || read == 0) break;
                await Task.Delay(10).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Bluetooth track chunk stream failed", ex);
        }
    }

    private void StartLiveSystemCaptureLocked()
    {
        var defaultId = _deviceManager.GetDefaultPlaybackDeviceId(out _);
        if (string.IsNullOrWhiteSpace(defaultId))
            throw new InvalidOperationException("دستگاه خروجی پیش‌فرض ویندوز یافت نشد.");

        var dev = _deviceManager.TryGetDeviceById(defaultId)
            ?? throw new InvalidOperationException("دسترسی به دستگاه پیش‌فرض ویندوز ناموفق بود.");

        _liveCapture = new WasapiLoopbackCapture(dev);
        _liveCaptureFormat = _liveCapture.WaveFormat;
        _liveAccum.Clear();
        _liveSeq = 0;
        _liveCapture.DataAvailable += OnLiveCaptureDataAvailable;
        _liveCapture.StartRecording();
    }

    private void OnLiveCaptureDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0 || _liveCaptureFormat == null || _hostUdpSender == null)
            return;

        int floatCount = AudioEngine.NormalizeToStereoFloat(e.Buffer.AsSpan(0, e.BytesRecorded), _liveCaptureFormat, ref _liveNormScratch);
        if (floatCount <= 0) return;

        int srcRate = _liveCaptureFormat.SampleRate;
        int srcFrames = floatCount / 2;

        if (srcRate == SyncProtocol.LiveSampleRate)
        {
            for (int i = 0; i < floatCount; i++)
                _liveAccum.Add(_liveNormScratch[i]);
        }
        else
        {
            // Fast linear stereo resample to 48000 Hz
            double ratio = srcRate / (double)SyncProtocol.LiveSampleRate;
            int outFrames = (int)(srcFrames / ratio);
            for (int f = 0; f < outFrames; f++)
            {
                double srcPos = f * ratio;
                int idx0 = Math.Min(srcFrames - 1, (int)srcPos);
                int idx1 = Math.Min(srcFrames - 1, idx0 + 1);
                float frac = (float)(srcPos - idx0);
                float l = _liveNormScratch[idx0 * 2] + (_liveNormScratch[idx1 * 2] - _liveNormScratch[idx0 * 2]) * frac;
                float r = _liveNormScratch[idx0 * 2 + 1] + (_liveNormScratch[idx1 * 2 + 1] - _liveNormScratch[idx0 * 2 + 1]) * frac;
                _liveAccum.Add(l);
                _liveAccum.Add(r);
            }
        }

        int samplesPerPacket = SyncProtocol.LiveFramesPerPacket * 2;
        Span<float> chunk = stackalloc float[samplesPerPacket];
        while (_liveAccum.Count >= samplesPerPacket)
        {
            for (int i = 0; i < samplesPerPacket; i++) chunk[i] = _liveAccum[i];
            _liveAccum.RemoveRange(0, samplesPerPacket);

            long ts = SyncProtocol.NowUnixMs();
            byte[] packet = SyncProtocol.PackLivePacket(++_liveSeq, ts, chunk);
            byte[]? toSend = _hostLiveDelayLine.PushAndPop(packet);
            if (toSend == null)
                continue;

            foreach (var g in _guests.Values)
            {
                if (g.Transport == "wifi" && g.RemoteIp != null)
                {
                    try
                    {
                        _hostUdpSender.Send(toSend, toSend.Length, new IPEndPoint(g.RemoteIp, g.UdpPort));
                    }
                    catch { }
                }
            }
        }
    }

    private void StopLiveCaptureLocked()
    {
        if (_liveCapture != null)
        {
            _liveCapture.DataAvailable -= OnLiveCaptureDataAvailable;
            try { _liveCapture.StopRecording(); } catch { }
            try { _liveCapture.Dispose(); } catch { }
            _liveCapture = null;
        }
        _liveCaptureFormat = null;
        _liveAccum.Clear();
    }

    private void ScheduleHostTrackPlay(long posMs, long targetServerMs)
    {
        try { _scheduledPlayCts?.Cancel(); } catch { }
        _scheduledPlayCts?.Dispose();
        var cts = new CancellationTokenSource();
        _scheduledPlayCts = cts;
        string? trackPath = _hostTrackPath;
        int syncOffset = _settings.SyncOffsetMs;
        if (string.IsNullOrEmpty(trackPath)) return;

        _ = Task.Run(async () =>
        {
            AudioFileReader? reader = null;
            IWavePlayer? player = null;
            try
            {
                long localTargetMs = targetServerMs + syncOffset;
                reader = new AudioFileReader(trackPath);
                long totalMs = Math.Max(0, (long)reader.TotalTime.TotalMilliseconds);
                reader.CurrentTime = TimeSpan.FromMilliseconds(Math.Clamp(posMs, 0, totalMs));
                player = CreateDefaultPlayer(reader);

                long delay = localTargetMs - SyncProtocol.NowUnixMs();
                if (delay > 5)
                {
                    try { await Task.Delay((int)delay, cts.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException)
                    {
                        player.Dispose();
                        reader.Dispose();
                        return;
                    }
                }
                if (cts.Token.IsCancellationRequested)
                {
                    player.Dispose();
                    reader.Dispose();
                    return;
                }

                long lateMs = SyncProtocol.NowUnixMs() - localTargetMs;
                if (lateMs > 8)
                {
                    reader.CurrentTime = TimeSpan.FromMilliseconds(Math.Clamp(posMs + lateMs, 0, totalMs));
                }

                lock (_lock)
                {
                    if (_role != SyncRole.Host || !_isPlaying || _hostTrackPath != trackPath || cts.Token.IsCancellationRequested)
                    {
                        player.Dispose();
                        reader.Dispose();
                        return;
                    }
                    StopHostTrackPlaybackOnly();
                    _hostTrackReader = reader;
                    _hostPlayer = player;
                    player.Play();
                }
            }
            catch
            {
                try { player?.Dispose(); } catch { }
                try { reader?.Dispose(); } catch { }
            }
        }, cts.Token);
    }

    private void StopHostTrackPlaybackOnly()
    {
        try { _hostPlayer?.Stop(); } catch { }
        try { _hostPlayer?.Dispose(); } catch { }
        _hostPlayer = null;
        try { _hostTrackReader?.Dispose(); } catch { }
        _hostTrackReader = null;
    }

    // ── Guest Loops ─────────────────────────────────────────────────────────

    private async Task GuestClockSyncLoopAsync(CancellationToken token)
    {
        // Rapid initial 5-ping calibration
        for (int i = 0; i < 5 && !token.IsCancellationRequested; i++)
        {
            SendGuestPing();
            try { await Task.Delay(120, token).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
        }

        while (!token.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(4000, token).ConfigureAwait(false);
                SendGuestPing();
            }
            catch (OperationCanceledException) { break; }
        }
    }

    private void SendGuestPing()
    {
        int seq = Interlocked.Increment(ref _pingSeq);
        long t1 = SyncProtocol.NowUnixMs();
        _pendingPings[seq] = t1;
        SendGuestMessageSafe(new SyncControlMessage { Type = "ping", Seq = seq, T1 = t1 });
    }

    private async Task GuestControlReadLoopAsync(StreamReader reader, string hostAddress, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                string? line = await reader.ReadLineAsync(token).ConfigureAwait(false);
                if (line == null) break;
                if (string.IsNullOrWhiteSpace(line)) continue;

                var msg = JsonSerializer.Deserialize<SyncControlMessage>(line, SyncProtocol.JsonOptions);
                if (msg == null) continue;

                switch (msg.Type)
                {
                    case "welcome":
                        lock (_lock)
                        {
                            _connectedHostName = msg.HostName ?? hostAddress;
                            _connectedHostPlatform = msg.HostPlatform ?? "android";
                            _contentMode = msg.Mode == "live" ? SyncContentMode.LiveSystemAudio : SyncContentMode.Track;
                            _currentTrack = msg.Track;
                            _isPlaying = msg.State?.IsPlaying ?? false;
                            _anchorPositionMs = msg.State?.PositionMs ?? 0;
                            _anchorServerTimeMs = msg.State?.ServerTimeMs ?? SyncProtocol.NowUnixMs();
                        }
                        if (msg.Track != null && _connectedHostTransport == "wifi")
                        {
                            _ = DownloadGuestTrackHttpAsync(hostAddress, msg.HttpPort ?? SyncProtocol.TrackHttpPort, msg.Track, msg.State);
                        }
                        else if (_contentMode == SyncContentMode.LiveSystemAudio)
                        {
                            StartGuestLivePlayer();
                        }
                        SyncStateChanged?.Invoke(GetSnapshot());
                        RaiseToast("success", $"متصل به {_connectedHostName}", "همگام‌سازی زمان فعال شد.");
                        break;

                    case "pong":
                        if (msg.Seq.HasValue && msg.T1.HasValue && msg.T2.HasValue && msg.T3.HasValue)
                        {
                            long t4 = SyncProtocol.NowUnixMs();
                            _pendingPings.TryRemove(msg.Seq.Value, out _);
                            var (rtt, offset) = SyncProtocol.ComputeClockSync(msg.T1.Value, msg.T2.Value, msg.T3.Value, t4);
                            long bestOffset = _clockSyncTracker.AddSample(rtt, offset);
                            lock (_lock)
                            {
                                _guestRttMs = (int)rtt;
                                _clockOffsetMs = bestOffset;
                            }
                        }
                        break;

                    case "track_meta":
                        if (msg.Track != null)
                        {
                            lock (_lock)
                            {
                                _contentMode = SyncContentMode.Track;
                                _currentTrack = msg.Track;
                                _isPlaying = false;
                                _anchorPositionMs = 0;
                            }
                            if (_connectedHostTransport == "wifi")
                            {
                                _ = DownloadGuestTrackHttpAsync(hostAddress, SyncProtocol.TrackHttpPort, msg.Track, null);
                            }
                            SyncStateChanged?.Invoke(GetSnapshot());
                        }
                        break;

                    case "track_chunk":
                        HandleGuestBluetoothTrackChunk(msg);
                        break;

                    case "live_config":
                        lock (_lock) { _contentMode = SyncContentMode.LiveSystemAudio; }
                        StartGuestLivePlayer();
                        SyncStateChanged?.Invoke(GetSnapshot());
                        break;

                    case "play_at":
                    case "seek_at":
                        if (msg.ServerTimeMs.HasValue)
                        {
                            long pos = msg.PositionMs ?? 0;
                            lock (_lock)
                            {
                                _isPlaying = true;
                                _anchorPositionMs = pos;
                                _anchorServerTimeMs = msg.ServerTimeMs.Value;
                            }
                            ScheduleGuestTrackPlay(pos, msg.ServerTimeMs.Value);
                            SyncStateChanged?.Invoke(GetSnapshot());
                        }
                        break;

                    case "pause":
                        lock (_lock)
                        {
                            _isPlaying = false;
                            _anchorPositionMs = msg.PositionMs ?? 0;
                            StopGuestPlaybackLocked();
                        }
                        SyncStateChanged?.Invoke(GetSnapshot());
                        break;

                    case "sync_pulse":
                        if (msg.ServerTimeMs.HasValue)
                        {
                            long offset;
                            int userOffset;
                            lock (_lock)
                            {
                                offset = _clockOffsetMs;
                                userOffset = _settings.SyncOffsetMs;
                            }
                            ScheduleLocalSyncBeep(msg.ServerTimeMs.Value, offset, userOffset);
                        }
                        break;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            AppLogger.Error("Guest control loop ended", ex);
        }
        finally
        {
            if (_role == SyncRole.Guest && !token.IsCancellationRequested)
            {
                StopSession(silent: true);
                RaiseToast("warning", "ارتباط با میزبان قطع شد", null);
            }
        }
    }

    private async Task DownloadGuestTrackHttpAsync(string ip, int httpPort, SyncTrackInfo track, SyncStatePayload? currentState)
    {
        try
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "KhsDualSoundSync");
            Directory.CreateDirectory(tempDir);
            string ext = track.Mime switch
            {
                "audio/wav" => ".wav",
                "audio/flac" => ".flac",
                "audio/mp4" => ".m4a",
                "audio/ogg" => ".ogg",
                _ => ".mp3"
            };
            string localPath = Path.Combine(tempDir, $"guest_{track.Id}{ext}");

            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
            await using var netStream = await http.GetStreamAsync($"http://{ip}:{httpPort}{track.HttpPath}").ConfigureAwait(false);
            await using (var fs = new FileStream(localPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await netStream.CopyToAsync(fs).ConfigureAwait(false);
            }

            lock (_lock)
            {
                _guestDownloadedTrackPath = localPath;
            }

            // Re-calibrate clock now that HTTP track download is complete
            for (int i = 0; i < 3; i++)
            {
                SendGuestPing();
                await Task.Delay(80).ConfigureAwait(false);
            }

            if (currentState != null && currentState.IsPlaying)
            {
                long elapsed = Math.Max(0, (SyncProtocol.NowUnixMs() + _clockOffsetMs) - currentState.ServerTimeMs);
                ScheduleGuestTrackPlay(currentState.PositionMs + elapsed + 400, (SyncProtocol.NowUnixMs() + _clockOffsetMs) + 400);
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Guest HTTP track download failed", ex);
            RaiseToast("error", "خطا در دریافت آهنگ از میزبان", ex.Message);
        }
    }

    private void HandleGuestBluetoothTrackChunk(SyncControlMessage msg)
    {
        if (string.IsNullOrEmpty(msg.TrackId)) return;
        try
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "KhsDualSoundSync");
            Directory.CreateDirectory(tempDir);
            string path = Path.Combine(tempDir, $"guest_bt_{msg.TrackId}.mp3");

            if (_btTrackReceivingId != msg.TrackId)
            {
                _btTrackWriteStream?.Dispose();
                _btTrackWriteStream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
                _btTrackReceivingId = msg.TrackId;
            }

            if (!string.IsNullOrEmpty(msg.Data) && _btTrackWriteStream != null)
            {
                byte[] bytes = Convert.FromBase64String(msg.Data);
                _btTrackWriteStream.Write(bytes, 0, bytes.Length);
            }

            if (msg.Eof == true)
            {
                _btTrackWriteStream?.Dispose();
                _btTrackWriteStream = null;
                lock (_lock) { _guestDownloadedTrackPath = path; }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Bluetooth track chunk receive failed", ex);
        }
    }

    private void ScheduleGuestTrackPlay(long posMs, long targetServerMs)
    {
        try { _scheduledPlayCts?.Cancel(); } catch { }
        _scheduledPlayCts?.Dispose();
        var cts = new CancellationTokenSource();
        _scheduledPlayCts = cts;

        _ = Task.Run(async () =>
        {
            AudioFileReader? reader = null;
            IWavePlayer? player = null;
            try
            {
                long localTargetMs;
                string? trackPath;
                int volPercent;
                bool muted;
                lock (_lock)
                {
                    localTargetMs = targetServerMs - _clockOffsetMs + _settings.SyncOffsetMs;
                    trackPath = _guestDownloadedTrackPath;
                    volPercent = _guestVolumePercent;
                    muted = _guestMuted;
                }

                if (string.IsNullOrEmpty(trackPath) || !File.Exists(trackPath))
                    return;

                reader = new AudioFileReader(trackPath);
                long totalMs = Math.Max(0, (long)reader.TotalTime.TotalMilliseconds);
                reader.CurrentTime = TimeSpan.FromMilliseconds(Math.Clamp(posMs, 0, totalMs));
                var vol = new VolumeSampleProviderWrapper(reader)
                {
                    Volume = muted ? 0f : volPercent / 100f
                };
                player = CreateDefaultPlayer(vol);

                long delay = localTargetMs - SyncProtocol.NowUnixMs();
                if (delay > 5)
                {
                    try { await Task.Delay((int)delay, cts.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException)
                    {
                        player.Dispose();
                        reader.Dispose();
                        return;
                    }
                }
                if (cts.Token.IsCancellationRequested)
                {
                    player.Dispose();
                    reader.Dispose();
                    return;
                }

                long lateMs = SyncProtocol.NowUnixMs() - localTargetMs;
                if (lateMs > 8)
                {
                    reader.CurrentTime = TimeSpan.FromMilliseconds(Math.Clamp(posMs + lateMs, 0, totalMs));
                }

                lock (_lock)
                {
                    if (_role != SyncRole.Guest || string.IsNullOrEmpty(_guestDownloadedTrackPath) || cts.Token.IsCancellationRequested)
                    {
                        player.Dispose();
                        reader.Dispose();
                        return;
                    }

                    StopGuestPlaybackLocked();
                    vol.Volume = _guestMuted ? 0f : _guestVolumePercent / 100f;
                    _guestTrackReader = reader;
                    _guestVolumeWrapper = vol;
                    _guestPlayer = player;
                    player.Play();
                }
            }
            catch
            {
                try { player?.Dispose(); } catch { }
                try { reader?.Dispose(); } catch { }
            }
        }, cts.Token);
    }

    private void StartGuestLivePlayer()
    {
        lock (_lock)
        {
            StopGuestPlaybackLocked();
            var wf = new WaveFormat(SyncProtocol.LiveSampleRate, 16, SyncProtocol.LiveChannels);
            var buf = new BufferedWaveProvider(wf)
            {
                BufferDuration = TimeSpan.FromMilliseconds(400),
                DiscardOnBufferOverflow = true
            };
            var vol = new VolumeSampleProviderWrapper(buf.ToSampleProvider())
            {
                Volume = _guestMuted ? 0f : _guestVolumePercent / 100f
            };
            var player = CreateDefaultPlayer(vol);
            _guestLiveBuffer = buf;
            _guestVolumeWrapper = vol;
            _guestPlayer = player;
            player.Play();
        }
    }

    private async Task GuestUdpAudioLoopAsync(UdpClient udp, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                var res = await udp.ReceiveAsync(token).ConfigureAwait(false);
                if (SyncProtocol.TryUnpackLivePacket(res.Buffer, out _, out _, out _, out _, out byte[] pcm))
                {
                    byte[]? delayed = _guestLiveDelayLine.PushAndPop(pcm);
                    if (delayed != null)
                        _guestLiveBuffer?.AddSamples(delayed, 0, delayed.Length);
                }
            }
            catch (OperationCanceledException) { break; }
            catch { }
        }
    }

    private void StopGuestPlaybackLocked()
    {
        try { _guestPlayer?.Stop(); } catch { }
        try { _guestPlayer?.Dispose(); } catch { }
        _guestPlayer = null;
        try { _guestTrackReader?.Dispose(); } catch { }
        _guestTrackReader = null;
        _guestLiveBuffer = null;
        _guestVolumeWrapper = null;
    }

    private void ScheduleLocalSyncBeep(long targetServerMs, long clockOffsetMs, int syncOffsetMs)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                long localTarget = targetServerMs - clockOffsetMs + syncOffsetMs;
                long delay = localTarget - SyncProtocol.NowUnixMs();
                if (delay > 4)
                    await Task.Delay((int)delay).ConfigureAwait(false);

                float[] samples = SyncTestGenerator.CreateStandalonePulseBuffer(48000);
                var provider = new FloatArraySampleProvider(samples, 48000);
                using var player = CreateDefaultPlayer(provider);
                player.Play();
                await Task.Delay(200).ConfigureAwait(false);
                player.Stop();
            }
            catch { }
        });
    }

    private IWavePlayer CreateDefaultPlayer(ISampleProvider source)
    {
        try
        {
            string? defId = _deviceManager.GetDefaultPlaybackDeviceId(out _);
            if (!string.IsNullOrWhiteSpace(defId))
            {
                var dev = _deviceManager.TryGetDeviceById(defId);
                if (dev != null)
                {
                    var wasapi = new WasapiOut(dev, AudioClientShareMode.Shared, false, 40);
                    wasapi.Init(source);
                    return wasapi;
                }
            }
        }
        catch { }

        var waveOut = new WaveOutEvent { DesiredLatency = 80, NumberOfBuffers = 3 };
        waveOut.Init(source);
        return waveOut;
    }

    private RadarBeaconMessage BuildSelfBeacon()
    {
        lock (_lock)
        {
            return new RadarBeaconMessage
            {
                Proto = SyncProtocol.ProtocolId,
                DeviceId = _settings.DeviceId ?? string.Empty,
                Name = _settings.DeviceName ?? "KHS Windows",
                Platform = "windows",
                Role = _role switch
                {
                    SyncRole.Host => "host",
                    SyncRole.Guest => "guest",
                    _ => "idle"
                },
                Mode = _role == SyncRole.Host
                    ? (_contentMode == SyncContentMode.LiveSystemAudio ? "live" : "track")
                    : "idle",
                TcpPort = SyncProtocol.ControlTcpPort,
                HttpPort = SyncProtocol.TrackHttpPort,
                UdpPort = SyncProtocol.LiveUdpPort,
                TrackTitle = _currentTrack?.Title,
                IsPlaying = _isPlaying
            };
        }
    }

    private long ComputeCurrentPositionMsLocked()
    {
        if (!_isPlaying) return _anchorPositionMs;
        long elapsed = Math.Max(0, SyncProtocol.NowUnixMs() - _anchorServerTimeMs);
        long pos = _anchorPositionMs + elapsed;
        if (_currentTrack != null && _currentTrack.DurationMs > 0)
            pos = Math.Min(pos, _currentTrack.DurationMs);
        return pos;
    }

    private void BroadcastToGuests(SyncControlMessage msg)
    {
        foreach (var g in _guests.Values)
            g.Send(msg);
    }

    private void SendGuestMessageSafe(SyncControlMessage msg)
    {
        try
        {
            _guestWriter?.Write(SyncProtocol.SerializeLine(msg));
        }
        catch { }
    }

    private void RaiseToast(string kind, string title, string? detail)
    {
        ToastRaised?.Invoke(new ToastMessage { Kind = kind, Title = title, Detail = detail });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopSession(silent: true);
        _radar.Dispose();
    }

    private sealed class HostGuestConnection : IDisposable
    {
        private readonly StreamWriter _writer;
        private readonly TcpClient? _tcpClient;
        private readonly BluetoothClient? _btClient;
        private readonly object _writeLock = new();

        public string ConnectionKey { get; }
        public string DeviceId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Platform { get; set; } = "android";
        public string Transport { get; }
        public IPAddress? RemoteIp { get; }
        public int UdpPort { get; set; } = SyncProtocol.LiveUdpPort;
        public int RttMs { get; set; }

        public HostGuestConnection(string key, StreamWriter writer, TcpClient? tcp, BluetoothClient? bt, IPAddress? ip, string transport)
        {
            ConnectionKey = key;
            _writer = writer;
            _tcpClient = tcp;
            _btClient = bt;
            RemoteIp = ip;
            Transport = transport;
        }

        public void Send(SyncControlMessage msg)
        {
            lock (_writeLock)
            {
                try { _writer.Write(SyncProtocol.SerializeLine(msg)); }
                catch { }
            }
        }

        public void Dispose()
        {
            try { _writer.Dispose(); } catch { }
            try { _tcpClient?.Dispose(); } catch { }
            try { _btClient?.Dispose(); } catch { }
        }
    }

    private sealed class VolumeSampleProviderWrapper : ISampleProvider
    {
        private readonly ISampleProvider _source;
        public volatile float Volume = 1.0f;
        public WaveFormat WaveFormat => _source.WaveFormat;

        public VolumeSampleProviderWrapper(ISampleProvider source)
        {
            _source = source;
        }

        public int Read(float[] buffer, int offset, int count)
        {
            int read = _source.Read(buffer, offset, count);
            float v = Volume;
            if (Math.Abs(v - 1.0f) > 0.001f)
            {
                for (int i = 0; i < read; i++)
                    buffer[offset + i] = Math.Clamp(buffer[offset + i] * v, -1f, 1f);
            }
            return read;
        }
    }

    private sealed class FloatArraySampleProvider : ISampleProvider
    {
        private readonly float[] _samples;
        private int _cursor;
        public WaveFormat WaveFormat { get; }

        public FloatArraySampleProvider(float[] samples, int sampleRate)
        {
            _samples = samples;
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2);
        }

        public int Read(float[] buffer, int offset, int count)
        {
            int rem = _samples.Length - _cursor;
            int n = Math.Min(rem, count);
            if (n > 0)
            {
                Array.Copy(_samples, _cursor, buffer, offset, n);
                _cursor += n;
            }
            if (n < count)
                Array.Clear(buffer, offset + n, count - n);
            return count;
        }
    }
}
