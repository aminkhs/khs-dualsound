using System.Runtime.InteropServices;
using System.Text.Json;
using KhsDualSound.App.Audio;
using KhsDualSound.App.Services;
using KhsDualSound.App.Sync;

namespace KhsDualSound.App;

internal static class Program
{
    private const string SingleInstanceMutexName = @"Local\KhsDualSound_SingleInstance_Mutex";

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    private const int AttachParentProcess = -1;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Any(a => a.Equals("--self-test", StringComparison.OrdinalIgnoreCase)))
        {
            return RunSelfTest();
        }

        using var mutex = new Mutex(true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "برنامه KHS DualSound هم‌اکنون در حال اجرا است (آیکون کنار ساعت ویندوز را بررسی کنید).",
                "KHS DualSound",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return 0;
        }

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        ApplicationConfiguration.Initialize();

        bool startMinimized = args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));

        using var deviceManager = new DeviceManager();
        var policyConfig = new PolicyConfigClient();
        var settingsService = new SettingsService();
        using var engine = new AudioEngine(deviceManager, policyConfig, settingsService);
        using var syncManager = new SyncSessionManager(settingsService, deviceManager);

        Application.ThreadException += (_, e) =>
        {
            AppLogger.Error("Unhandled UI thread exception", e.Exception);
            try { engine.Stop(silent: true); syncManager.StopSession(silent: true); } catch { }
            MessageBox.Show(
                $"خطای غیرمنتظره رخ داد و صدای ویندوز بازیابی شد:\n{e.Exception.Message}",
                "KHS DualSound",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        };

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            AppLogger.Error("Unhandled AppDomain exception", e.ExceptionObject as Exception);
            try { engine.Stop(silent: true); syncManager.StopSession(silent: true); } catch { }
        };

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            AppLogger.Error("Unobserved task exception", e.Exception);
            e.SetObserved();
        };

        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { engine.Stop(silent: true); syncManager.StopSession(silent: true); } catch { }
        };
        Application.ApplicationExit += (_, _) =>
        {
            try { engine.Stop(silent: true); syncManager.StopSession(silent: true); } catch { }
        };

        AppLogger.Info("KHS DualSound starting.");
        using var mainForm = new MainForm(engine, syncManager, startMinimized);
        Application.Run(mainForm);
        return 0;
    }

    private static int RunSelfTest()
    {
        if (!Console.IsOutputRedirected)
        {
            AttachConsole(AttachParentProcess);
        }

        try
        {
            using var deviceManager = new DeviceManager();
            var devices = deviceManager.EnumeratePlaybackDevices();
            string? defaultId = deviceManager.GetDefaultPlaybackDeviceId(out string? defaultName);

            var policy = new PolicyConfigClient();
            bool policyOk = policy.CanInitialize(out string? policyError);

            float[] pulse = SyncTestGenerator.CreateStandalonePulseBuffer(48000);
            float pulsePeak = pulse.Length > 0 ? pulse.Max(MathF.Abs) : 0f;

            var summary = new
            {
                ok = policyOk && devices.Count > 0 && pulsePeak > 0.1f,
                deviceCount = devices.Count,
                virtualDeviceCount = devices.Count(d => d.IsVirtual),
                defaultDevice = new { id = defaultId, name = defaultName },
                policyConfigInitialized = policyOk,
                policyError,
                syncPulseSamples = pulse.Length,
                syncPulsePeak = pulsePeak,
                devices = devices.Select(d => new { d.Name, Kind = d.Kind.ToString(), d.SampleRate, d.Channels, d.IsDefault, d.IsVirtual, d.IsVirtualHubCandidate, d.IsBluetooth, d.IsVbCable })
            };

            Console.WriteLine(JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
            return summary.ok ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Self-test failed: {ex}");
            return 1;
        }
    }
}
