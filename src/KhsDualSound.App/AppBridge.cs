using System.Diagnostics;
using System.Text.Json;
using KhsDualSound.App.Audio;
using KhsDualSound.App.Models;
using KhsDualSound.App.Services;
using KhsDualSound.App.Sync;
using Microsoft.Web.WebView2.WinForms;

namespace KhsDualSound.App;

public sealed class AppBridge : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly AudioEngine _engine;
    private readonly SyncSessionManager _syncManager;
    private readonly WebView2 _webView;
    private readonly Control _uiDispatcher;
    private readonly Action<ThemeMode> _onThemeUpdated;
    private readonly Action<bool, string> _onHotkeyUpdated;
    private readonly Action _onMinimizeToTrayRequested;
    private readonly System.Windows.Forms.Timer _meterTimer;
    private readonly SemaphoreSlim _commandGate = new(1, 1);

    private bool _disposed;

    public AppBridge(
        AudioEngine engine,
        SyncSessionManager syncManager,
        WebView2 webView,
        Control uiDispatcher,
        Action<ThemeMode> onThemeUpdated,
        Action<bool, string> onHotkeyUpdated,
        Action onMinimizeToTrayRequested)
    {
        _engine = engine;
        _syncManager = syncManager;
        _webView = webView;
        _uiDispatcher = uiDispatcher;
        _onThemeUpdated = onThemeUpdated;
        _onHotkeyUpdated = onHotkeyUpdated;
        _onMinimizeToTrayRequested = onMinimizeToTrayRequested;

        _engine.StateChanged += OnEngineStateChanged;
        _engine.ToastRaised += OnEngineToastRaised;
        _syncManager.SyncStateChanged += OnSyncStateChanged;
        _syncManager.ToastRaised += OnEngineToastRaised;

        _meterTimer = new System.Windows.Forms.Timer { Interval = 33 }; // ~30 fps
        _meterTimer.Tick += (_, _) => PublishLevels();
        _meterTimer.Start();
    }

    /// <summary>
    /// Parses incoming WebView2 WebMessageAsJson, accepting both a JSON object and a double-encoded JSON string.
    /// </summary>
    public static BridgeRequest? ParseWebMessage(string rawJson)
    {
        if (string.IsNullOrWhiteSpace(rawJson))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            if (doc.RootElement.ValueKind == JsonValueKind.String)
            {
                string? innerJson = doc.RootElement.GetString();
                if (string.IsNullOrWhiteSpace(innerJson))
                    return null;
                return JsonSerializer.Deserialize<BridgeRequest>(innerJson, JsonOptions);
            }

            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                return doc.RootElement.Deserialize<BridgeRequest>(JsonOptions);
            }

            return null;
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to parse WebView2 message", ex);
            return null;
        }
    }

    public void PushCurrentState()
    {
        if (_disposed) return;
        _ = Task.Run(() =>
        {
            try
            {
                if (_disposed) return;
                PostEvent("stateChanged", _engine.GetSnapshot());
                PostEvent("syncStateChanged", _syncManager.GetSnapshot());
            }
            catch (Exception ex)
            {
                AppLogger.Error("PushCurrentState failed", ex);
            }
        });
    }

    public void HandleWebMessage(string rawJson)
    {
        var req = ParseWebMessage(rawJson);
        if (req == null || string.IsNullOrWhiteSpace(req.Action))
            return;

        // Lightweight immediate actions (UI thread safe & non-blocking)
        if (req.Action is "minimizeToTray" or "setVolume" or "setDelay" or "setSyncOffset" or "setSyncVolume" or "openExternalUrl")
        {
            try
            {
                object? data = Dispatch(req.Action, req.Payload);
                SendResponse(new BridgeResponse { Id = req.Id, Ok = true, Data = data });
            }
            catch (Exception ex)
            {
                AppLogger.Error($"Dispatch({req.Action}) failed", ex);
                SendResponse(new BridgeResponse { Id = req.Id, Ok = false, Error = ex.Message });
            }
            return;
        }

        // Heavy audio/device/COM/network commands run off the WinForms UI thread so WebView2 never freezes
        _ = ExecuteSerializedAsync(req);
    }

    private async Task ExecuteSerializedAsync(BridgeRequest req)
    {
        await _commandGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed) return;
            object? data = await DispatchAsync(req.Action, req.Payload).ConfigureAwait(false);
            SendResponse(new BridgeResponse
            {
                Id = req.Id,
                Ok = true,
                Data = data
            });
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Async Dispatch({req.Action}) failed", ex);
            SendResponse(new BridgeResponse
            {
                Id = req.Id,
                Ok = false,
                Error = ex.Message
            });
        }
        finally
        {
            _commandGate.Release();
        }
    }

    private async Task<object?> DispatchAsync(string action, JsonElement? payload)
    {
        switch (action)
        {
            case "joinRadarPeer":
            {
                if (!payload.HasValue || !payload.Value.TryGetProperty("peer", out var peerEl))
                    throw new InvalidOperationException("اطلاعات دستگاه انتخاب‌شده ناقص است.");
                var peer = peerEl.Deserialize<RadarPeer>(JsonOptions)
                    ?? throw new InvalidOperationException("اطلاعات دستگاه نامعتبر است.");
                await _syncManager.JoinPeerAsync(peer).ConfigureAwait(false);
                return _syncManager.GetSnapshot();
            }

            case "joinManualHost":
            {
                string ip = GetString(payload, "ip");
                await _syncManager.JoinManualIpAsync(ip).ConfigureAwait(false);
                return _syncManager.GetSnapshot();
            }

            default:
                return await Task.Run(() => Dispatch(action, payload)).ConfigureAwait(false);
        }
    }

    private object? Dispatch(string action, JsonElement? payload)
    {
        switch (action)
        {
            case "getState":
                return _engine.GetSnapshot();

            case "refreshDevices":
                return _engine.GetSnapshot();

            case "start":
            {
                var (ok, err) = _engine.Start();
                if (!ok) throw new InvalidOperationException(err ?? "خطا در شروع پخش.");
                return _engine.GetSnapshot();
            }

            case "stop":
                _engine.Stop();
                return _engine.GetSnapshot();

            case "toggle":
            {
                var (ok, err) = _engine.Toggle();
                if (!ok) throw new InvalidOperationException(err ?? "خطا در تغییر وضعیت پخش.");
                return _engine.GetSnapshot();
            }

            case "syncTest":
                _engine.TriggerSyncTest();
                return true;

            case "swapOutputs":
                _engine.SwapOutputs();
                return _engine.GetSnapshot();

            case "setMode":
            {
                string modeStr = GetString(payload, "mode");
                if (Enum.TryParse<RoutingMode>(modeStr, ignoreCase: true, out var mode))
                    _engine.SetMode(mode);
                return _engine.GetSnapshot();
            }

            case "setOutputDevice":
            {
                string channel = GetString(payload, "channel");
                string deviceId = GetString(payload, "deviceId");
                _engine.SetOutputDevice(channel, deviceId);
                return _engine.GetSnapshot();
            }

            case "setVolume":
            {
                string channel = GetString(payload, "channel");
                int volume = GetInt(payload, "volume");
                _engine.SetVolume(channel, volume);
                return true;
            }

            case "setMuted":
            {
                string channel = GetString(payload, "channel");
                bool muted = GetBool(payload, "muted");
                _engine.SetMuted(channel, muted);
                return _engine.GetSnapshot();
            }

            case "setDelay":
            {
                string channel = GetString(payload, "channel");
                int delayMs = GetInt(payload, "delayMs");
                _engine.SetDelayMs(channel, delayMs);
                return _engine.GetSnapshot();
            }

            case "updateSettings":
            {
                int bufferMs = GetInt(payload, "bufferMs", 20);
                string? virtualDeviceId = GetNullableString(payload, "virtualDeviceId");
                string themeStr = GetString(payload, "theme", "Light");
                bool startWithWindows = GetBool(payload, "startWithWindows");
                bool hotkeyEnabled = GetBool(payload, "globalHotkeyEnabled", true);
                string hotkey = GetString(payload, "globalHotkey", "Ctrl+Alt+D");

                if (!Enum.TryParse<ThemeMode>(themeStr, ignoreCase: true, out var theme))
                    theme = ThemeMode.Light;

                AutoStartService.SetEnabled(startWithWindows);
                _engine.UpdateAdvancedSettings(bufferMs, virtualDeviceId, theme, startWithWindows, hotkeyEnabled, hotkey);
                RunOnUiThread(() =>
                {
                    _onThemeUpdated(theme);
                    _onHotkeyUpdated(hotkeyEnabled, hotkey);
                });
                return _engine.GetSnapshot();
            }

            case "setTheme":
            {
                string themeStr = GetString(payload, "theme", "Light");
                if (!Enum.TryParse<ThemeMode>(themeStr, ignoreCase: true, out var theme))
                    theme = ThemeMode.Light;

                var current = _engine.GetSettings();
                _engine.UpdateAdvancedSettings(
                    current.BufferMs,
                    current.VirtualDeviceId,
                    theme,
                    current.StartWithWindows,
                    current.GlobalHotkeyEnabled,
                    current.GlobalHotkey);
                RunOnUiThread(() => _onThemeUpdated(theme));
                return _engine.GetSnapshot();
            }

            case "applyPreset":
            {
                string presetId = GetString(payload, "presetId");
                _engine.ApplyPreset(presetId);
                return _engine.GetSnapshot();
            }

            case "savePreset":
            {
                string name = GetString(payload, "name");
                _engine.SaveCurrentAsPreset(name);
                return _engine.GetSnapshot();
            }

            case "deletePreset":
            {
                string presetId = GetString(payload, "presetId");
                _engine.DeletePreset(presetId);
                return _engine.GetSnapshot();
            }

            case "restoreDefaultDevice":
            {
                var (ok, err) = _engine.RestorePendingDefaultDevice();
                if (!ok) throw new InvalidOperationException(err ?? "بازیابی ناموفق بود.");
                return _engine.GetSnapshot();
            }

            case "minimizeToTray":
                RunOnUiThread(_onMinimizeToTrayRequested);
                return true;

            case "openExternalUrl":
            {
                string url = GetString(payload, "url");
                if (Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
                    (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
                {
                    Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
                }
                return true;
            }

            // ── Cross-Platform Sync & Radar Actions ───────────────────────────
            case "getSyncState":
                return _syncManager.GetSnapshot();

            case "refreshRadar":
                _syncManager.RefreshRadar();
                return _syncManager.GetSnapshot();

            case "setDeviceName":
                _syncManager.SetDeviceName(GetString(payload, "name"));
                return _syncManager.GetSnapshot();

            case "setSyncTransport":
            {
                string t = GetString(payload, "transport", "Wifi");
                var mode = t.Equals("bluetooth", StringComparison.OrdinalIgnoreCase)
                    ? SyncTransportMode.Bluetooth
                    : SyncTransportMode.Wifi;
                _syncManager.SetTransport(mode);
                return _syncManager.GetSnapshot();
            }

            case "startSyncHost":
            {
                string m = GetString(payload, "contentMode", "Track");
                var mode = m.Equals("LiveSystemAudio", StringComparison.OrdinalIgnoreCase) ||
                           m.Equals("live", StringComparison.OrdinalIgnoreCase)
                    ? SyncContentMode.LiveSystemAudio
                    : SyncContentMode.Track;
                _syncManager.StartHost(mode);
                return _syncManager.GetSnapshot();
            }

            case "stopSync":
                _syncManager.StopSession();
                return _syncManager.GetSnapshot();

            case "pickTrackFile":
            {
                string? chosenPath = null;
                if (_uiDispatcher.IsHandleCreated && !_uiDispatcher.IsDisposed)
                {
                    chosenPath = (string?)_uiDispatcher.Invoke(() =>
                    {
                        using var dlg = new OpenFileDialog
                        {
                            Title = "انتخاب فایل آهنگ برای پخش همزمان",
                            Filter = "Audio Files|*.mp3;*.wav;*.m4a;*.aac;*.flac;*.ogg|All Files|*.*"
                        };
                        return dlg.ShowDialog(_uiDispatcher) == DialogResult.OK ? dlg.FileName : null;
                    });
                }
                if (!string.IsNullOrWhiteSpace(chosenPath))
                {
                    _syncManager.SetHostTrackFile(chosenPath);
                }
                return _syncManager.GetSnapshot();
            }

            case "syncPlay":
                _syncManager.HostPlayOrResume();
                return _syncManager.GetSnapshot();

            case "syncPause":
                _syncManager.HostPause();
                return _syncManager.GetSnapshot();

            case "syncSeek":
                _syncManager.HostSeek(GetLong(payload, "positionMs"));
                return _syncManager.GetSnapshot();

            case "syncPulse":
                _syncManager.TriggerSyncPulse();
                return true;

            case "setSyncOffset":
                _syncManager.SetSyncOffsetMs(GetInt(payload, "offsetMs"));
                return _syncManager.GetSnapshot();

            case "setSyncVolume":
                _syncManager.SetGuestVolume(GetInt(payload, "volume", 100));
                return true;

            case "setSyncMuted":
                _syncManager.SetGuestMuted(GetBool(payload, "muted"));
                return _syncManager.GetSnapshot();

            default:
                throw new InvalidOperationException($"Unknown action: {action}");
        }
    }

    private void OnEngineStateChanged(EngineSnapshot snapshot)
    {
        PostEvent("stateChanged", snapshot);
    }

    private void OnSyncStateChanged(SyncSnapshot snapshot)
    {
        PostEvent("syncStateChanged", snapshot);
    }

    private void OnEngineToastRaised(ToastMessage toast)
    {
        PostEvent("toast", toast);
    }

    private void PublishLevels()
    {
        if (_disposed || !_uiDispatcher.Visible || !_uiDispatcher.IsHandleCreated || _webView.CoreWebView2 == null)
            return;

        var levels = _engine.GetLevels();
        PostEvent("levels", levels);
    }

    private void SendResponse(BridgeResponse response)
    {
        string json = JsonSerializer.Serialize(response, JsonOptions);
        PostJsonOnUiThread(json);
    }

    private void PostEvent(string eventName, object payload)
    {
        if (_disposed) return;
        string json = JsonSerializer.Serialize(new BridgeEvent
        {
            Event = eventName,
            Data = payload
        }, JsonOptions);
        PostJsonOnUiThread(json);
    }

    private void RunOnUiThread(Action action)
    {
        if (_disposed || _uiDispatcher.IsDisposed || !_uiDispatcher.IsHandleCreated)
            return;

        if (_uiDispatcher.InvokeRequired)
        {
            try
            {
                _uiDispatcher.BeginInvoke(action);
            }
            catch (Exception ex)
            {
                AppLogger.Error("BeginInvoke failed", ex);
            }
        }
        else
        {
            action();
        }
    }

    private void PostJsonOnUiThread(string json)
    {
        if (_disposed || _uiDispatcher.IsDisposed || !_uiDispatcher.IsHandleCreated)
            return;

        void Send()
        {
            if (_disposed || _webView.IsDisposed || _webView.CoreWebView2 == null)
                return;
            try
            {
                _webView.CoreWebView2.PostWebMessageAsJson(json);
            }
            catch (Exception ex)
            {
                AppLogger.Error("PostWebMessageAsJson failed", ex);
            }
        }

        if (_uiDispatcher.InvokeRequired)
        {
            try
            {
                _uiDispatcher.BeginInvoke((Action)Send);
            }
            catch (Exception ex)
            {
                AppLogger.Error("PostJsonOnUiThread BeginInvoke failed", ex);
            }
        }
        else
        {
            Send();
        }
    }

    private static string GetString(JsonElement? payload, string prop, string fallback = "")
    {
        if (payload.HasValue && payload.Value.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String)
            return el.GetString() ?? fallback;
        return fallback;
    }

    private static string? GetNullableString(JsonElement? payload, string prop)
    {
        if (payload.HasValue && payload.Value.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String)
            return el.GetString();
        return null;
    }

    private static int GetInt(JsonElement? payload, string prop, int fallback = 0)
    {
        if (payload.HasValue && payload.Value.TryGetProperty(prop, out var el) && el.TryGetInt32(out int val))
            return val;
        return fallback;
    }

    private static long GetLong(JsonElement? payload, string prop, long fallback = 0)
    {
        if (payload.HasValue && payload.Value.TryGetProperty(prop, out var el) && el.TryGetInt64(out long val))
            return val;
        return fallback;
    }

    private static bool GetBool(JsonElement? payload, string prop, bool fallback = false)
    {
        if (payload.HasValue && payload.Value.TryGetProperty(prop, out var el) &&
            (el.ValueKind == JsonValueKind.True || el.ValueKind == JsonValueKind.False))
            return el.GetBoolean();
        return fallback;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _meterTimer.Stop();
        _meterTimer.Dispose();
        _engine.StateChanged -= OnEngineStateChanged;
        _engine.ToastRaised -= OnEngineToastRaised;
        _syncManager.SyncStateChanged -= OnSyncStateChanged;
        _syncManager.ToastRaised -= OnEngineToastRaised;
        _commandGate.Dispose();
    }
}
