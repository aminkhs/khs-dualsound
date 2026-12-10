using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using InTheHand.Net.Bluetooth;
using InTheHand.Net.Sockets;
using KhsDualSound.App.Services;

namespace KhsDualSound.App.Sync;

public sealed class RadarDiscoveryService : IDisposable
{
    private readonly string _selfDeviceId;
    private readonly Func<RadarBeaconMessage> _beaconProvider;
    private readonly ConcurrentDictionary<string, RadarPeer> _peers = new(StringComparer.OrdinalIgnoreCase);

    private UdpClient? _udpListener;
    private UdpClient? _udpSender;
    private CancellationTokenSource? _cts;
    private Task? _listenTask;
    private Task? _broadcastTask;
    private Task? _btScanTask;
    private volatile bool _bluetoothScanActive;
    private bool _disposed;

    public event Action? PeersChanged;

    public bool IsBluetoothSupported { get; }

    public RadarDiscoveryService(string selfDeviceId, Func<RadarBeaconMessage> beaconProvider)
    {
        _selfDeviceId = selfDeviceId;
        _beaconProvider = beaconProvider;

        try
        {
            IsBluetoothSupported = BluetoothRadio.Default != null;
        }
        catch
        {
            IsBluetoothSupported = false;
        }
    }

    public void Start()
    {
        if (_cts != null || _disposed) return;

        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        try
        {
            _udpListener = new UdpClient();
            _udpListener.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _udpListener.Client.Bind(new IPEndPoint(IPAddress.Any, SyncProtocol.DiscoveryUdpPort));
            _udpListener.EnableBroadcast = true;
        }
        catch (Exception ex)
        {
            AppLogger.Error("Radar UDP bind failed", ex);
        }

        try
        {
            _udpSender = new UdpClient { EnableBroadcast = true };
        }
        catch (Exception ex)
        {
            AppLogger.Error("Radar UDP sender init failed", ex);
        }

        _listenTask = Task.Run(() => ListenLoopAsync(token), token);
        _broadcastTask = Task.Run(() => BroadcastLoopAsync(token), token);
        _btScanTask = Task.Run(() => BluetoothScanLoopAsync(token), token);
    }

    public void SetBluetoothScanActive(bool active)
    {
        _bluetoothScanActive = active;
        if (active)
        {
            _ = ScanBluetoothOnceAsync();
        }
        else
        {
            bool removed = false;
            foreach (var kv in _peers)
            {
                if (string.Equals(kv.Value.Transport, "bluetooth", StringComparison.OrdinalIgnoreCase))
                {
                    if (_peers.TryRemove(kv.Key, out _)) removed = true;
                }
            }
            if (removed) PeersChanged?.Invoke();
        }
    }

    public void TriggerImmediateRefresh()
    {
        SendBeaconOnce();
        if (_bluetoothScanActive)
            _ = ScanBluetoothOnceAsync();
    }

    public List<RadarPeer> GetActivePeers()
    {
        long now = SyncProtocol.NowUnixMs();
        var result = new List<RadarPeer>();
        bool pruned = false;

        foreach (var kv in _peers)
        {
            long maxAge = string.Equals(kv.Value.Transport, "bluetooth", StringComparison.OrdinalIgnoreCase) ? 20000 : 6500;
            if (now - kv.Value.LastSeenUtcMs > maxAge)
            {
                if (_peers.TryRemove(kv.Key, out _)) pruned = true;
            }
            else
            {
                result.Add(kv.Value);
            }
        }

        if (pruned)
            PeersChanged?.Invoke();

        return result
            .OrderByDescending(p => string.Equals(p.Role, "host", StringComparison.OrdinalIgnoreCase))
            .ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static List<string> GetLocalIpv4Addresses()
    {
        var list = new List<string>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address))
                    {
                        list.Add(ua.Address.ToString());
                    }
                }
            }
        }
        catch
        {
        }
        return list.Distinct().ToList();
    }

    private async Task ListenLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested && _udpListener != null)
        {
            try
            {
                var res = await _udpListener.ReceiveAsync(token).ConfigureAwait(false);
                string json = Encoding.UTF8.GetString(res.Buffer);
                var beacon = JsonSerializer.Deserialize<RadarBeaconMessage>(json, SyncProtocol.JsonOptions);
                if (beacon == null || beacon.Proto != SyncProtocol.ProtocolId)
                    continue;
                if (string.Equals(beacon.DeviceId, _selfDeviceId, StringComparison.OrdinalIgnoreCase))
                    continue;

                string key = $"wifi:{beacon.DeviceId}";
                var peer = new RadarPeer
                {
                    DeviceId = beacon.DeviceId,
                    Name = string.IsNullOrWhiteSpace(beacon.Name) ? res.RemoteEndPoint.Address.ToString() : beacon.Name,
                    Platform = beacon.Platform,
                    Role = beacon.Role,
                    Mode = beacon.Mode,
                    Transport = "wifi",
                    Address = res.RemoteEndPoint.Address.ToString(),
                    TcpPort = beacon.TcpPort,
                    HttpPort = beacon.HttpPort,
                    UdpPort = beacon.UdpPort,
                    TrackTitle = beacon.TrackTitle,
                    IsPlaying = beacon.IsPlaying,
                    LastSeenUtcMs = SyncProtocol.NowUnixMs()
                };

                bool isNewOrChanged = !_peers.TryGetValue(key, out var prev) ||
                    prev.Name != peer.Name ||
                    prev.Role != peer.Role ||
                    prev.Mode != peer.Mode ||
                    prev.TrackTitle != peer.TrackTitle ||
                    prev.IsPlaying != peer.IsPlaying ||
                    prev.Address != peer.Address;

                _peers[key] = peer;
                if (isNewOrChanged)
                    PeersChanged?.Invoke();
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                await Task.Delay(250, token).ConfigureAwait(false);
            }
        }
    }

    private async Task BroadcastLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            SendBeaconOnce();
            try
            {
                // Prune stale peers periodically
                GetActivePeers();
                await Task.Delay(1500, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void SendBeaconOnce()
    {
        if (_udpSender == null) return;
        try
        {
            var beacon = _beaconProvider();
            byte[] payload = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(beacon, SyncProtocol.JsonOptions));

            var targets = new HashSet<IPAddress> { IPAddress.Broadcast };
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                        continue;

                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null)
                            continue;

                        byte[] ipBytes = ua.Address.GetAddressBytes();
                        byte[] maskBytes = ua.IPv4Mask.GetAddressBytes();
                        byte[] bcast = new byte[4];
                        for (int i = 0; i < 4; i++)
                            bcast[i] = (byte)(ipBytes[i] | ~maskBytes[i]);

                        targets.Add(new IPAddress(bcast));
                    }
                }
            }
            catch { }

            foreach (var ip in targets)
            {
                try
                {
                    _udpSender.Send(payload, payload.Length, new IPEndPoint(ip, SyncProtocol.DiscoveryUdpPort));
                }
                catch { }
            }
        }
        catch
        {
        }
    }

    private async Task BluetoothScanLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            if (_bluetoothScanActive && IsBluetoothSupported)
            {
                await ScanBluetoothOnceAsync().ConfigureAwait(false);
            }
            try
            {
                await Task.Delay(8000, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task ScanBluetoothOnceAsync()
    {
        if (!IsBluetoothSupported) return;
        await Task.Run(() =>
        {
            try
            {
                using var client = new BluetoothClient();
                var devices = client.DiscoverDevices(12);
                long now = SyncProtocol.NowUnixMs();
                bool changed = false;

                foreach (var d in devices)
                {
                    string mac = d.DeviceAddress.ToString();
                    string key = $"bt:{mac}";
                    var peer = new RadarPeer
                    {
                        DeviceId = key,
                        Name = string.IsNullOrWhiteSpace(d.DeviceName) ? mac : d.DeviceName,
                        Platform = "android",
                        Role = "host",
                        Mode = "track",
                        Transport = "bluetooth",
                        Address = mac,
                        LastSeenUtcMs = now
                    };
                    if (!_peers.ContainsKey(key)) changed = true;
                    _peers[key] = peer;
                }

                if (changed) PeersChanged?.Invoke();
            }
            catch (Exception ex)
            {
                AppLogger.Error("Bluetooth device scan failed", ex);
            }
        }).ConfigureAwait(false);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _cts?.Cancel(); } catch { }
        try { _udpListener?.Dispose(); } catch { }
        try { _udpSender?.Dispose(); } catch { }
        _cts?.Dispose();
    }
}
