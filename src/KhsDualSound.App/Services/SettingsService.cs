using System.Text.Json;
using KhsDualSound.App.Models;

namespace KhsDualSound.App.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly string _baseDirectory;
    private readonly string _settingsPath;
    private readonly string _recoveryPath;
    private readonly object _fileLock = new();
    private System.Threading.Timer? _saveDebounceTimer;
    private AppSettings? _pendingSettings;

    public SettingsService(string? customDirectory = null)
    {
        _baseDirectory = customDirectory ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KhsDualSound");
        _settingsPath = Path.Combine(_baseDirectory, "settings.json");
        _recoveryPath = Path.Combine(_baseDirectory, "recovery.json");
    }

    public void ScheduleSave(AppSettings settings)
    {
        lock (_fileLock)
        {
            _pendingSettings = settings;
            _saveDebounceTimer ??= new System.Threading.Timer(_ => FlushPendingSaves(), null, Timeout.Infinite, Timeout.Infinite);
            _saveDebounceTimer.Change(300, Timeout.Infinite);
        }
    }

    public void FlushPendingSaves()
    {
        lock (_fileLock)
        {
            if (_pendingSettings == null) return;
            var toSave = _pendingSettings;
            _pendingSettings = null;
            SaveSettings(toSave);
        }
    }

    public AppSettings LoadSettings()
    {
        lock (_fileLock)
        {
            try
            {
                if (File.Exists(_settingsPath))
                {
                    string json = File.ReadAllText(_settingsPath);
                    var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                    if (loaded != null)
                    {
                        EnsureDefaultPresets(loaded);
                        return loaded;
                    }
                }
            }
            catch
            {
                // Fall back to clean defaults if settings file was corrupted
            }

            var defaults = new AppSettings();
            EnsureDefaultPresets(defaults);
            return defaults;
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        lock (_fileLock)
        {
            Directory.CreateDirectory(_baseDirectory);
            string json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(_settingsPath, json);
        }
    }

    public RecoveryState? LoadRecoveryState()
    {
        lock (_fileLock)
        {
            try
            {
                if (!File.Exists(_recoveryPath))
                    return null;

                string json = File.ReadAllText(_recoveryPath);
                return JsonSerializer.Deserialize<RecoveryState>(json, JsonOptions);
            }
            catch
            {
                return null;
            }
        }
    }

    public void SaveRecoveryState(RecoveryState state)
    {
        lock (_fileLock)
        {
            Directory.CreateDirectory(_baseDirectory);
            string json = JsonSerializer.Serialize(state, JsonOptions);
            File.WriteAllText(_recoveryPath, json);
        }
    }

    public void ClearRecoveryState()
    {
        lock (_fileLock)
        {
            try
            {
                if (File.Exists(_recoveryPath))
                    File.Delete(_recoveryPath);
            }
            catch
            {
            }
        }
    }

    private static void EnsureDefaultPresets(AppSettings settings)
    {
        if (settings.Presets.Count > 0)
            return;

        settings.Presets.Add(new AudioPreset
        {
            Id = "builtin-movie-bt",
            Name = "فیلم دو نفره (سیمی + بلوتوث)",
            OutputAVolume = 100,
            OutputBVolume = 100,
            OutputADelayMs = 150,
            OutputBDelayMs = 0,
            IsBuiltIn = true
        });

        settings.Presets.Add(new AudioPreset
        {
            Id = "builtin-room-sync",
            Name = "پخش همزمان اسپیکر + هدفون",
            OutputAVolume = 100,
            OutputBVolume = 100,
            OutputADelayMs = 0,
            OutputBDelayMs = 0,
            IsBuiltIn = true
        });
    }
}
