import { useCallback, useEffect, useState } from "react";
import { OutputCard } from "./components/OutputCard";
import { SettingsDrawer } from "./components/SettingsDrawer";
import { SmartBanner } from "./components/SmartBanner";
import { StatusHeroCard } from "./components/StatusHeroCard";
import { ToastContainer } from "./components/ToastContainer";
import { TopBar } from "./components/TopBar";
import {
  hostBridge,
  type EngineSnapshot,
  type LevelMeterPayload,
  type RoutingMode,
  type ThemeMode,
  type ToastMessage
} from "./types/bridge";

const EMPTY_LEVELS: LevelMeterPayload = {
  peakA: 0,
  rmsA: 0,
  peakB: 0,
  rmsB: 0,
  driftPpmA: 0,
  driftPpmB: 0
};

function resolveEffectiveTheme(theme: ThemeMode): "light" | "dark" {
  if (theme === "Dark") return "dark";
  if (theme === "Light") return "light";
  return window.matchMedia?.("(prefers-color-scheme: dark)").matches ? "dark" : "light";
}

export function App() {
  const [snapshot, setSnapshot] = useState<EngineSnapshot | null>(null);
  const [initError, setInitError] = useState<string | null>(null);
  const [levels, setLevels] = useState<LevelMeterPayload>(EMPTY_LEVELS);
  const [toasts, setToasts] = useState<ToastMessage[]>([]);
  const [busy, setBusy] = useState(false);
  const [settingsOpen, setSettingsOpen] = useState(false);

  const pushToast = useCallback((toast: ToastMessage) => {
    setToasts((prev) => [...prev.slice(-3), toast]);
    window.setTimeout(() => {
      setToasts((prev) => prev.filter((item) => item.id !== toast.id));
    }, 4500);
  }, []);

  const loadInitialState = useCallback(() => {
    setInitError(null);
    hostBridge
      .invoke<EngineSnapshot>("getState")
      .then((initial) => {
        setSnapshot(initial);
      })
      .catch((err) => {
        setInitError(err instanceof Error ? err.message : String(err));
      });
  }, []);

  useEffect(() => {
    let active = true;
    hostBridge
      .invoke<EngineSnapshot>("getState")
      .then((initial) => {
        if (active) setSnapshot(initial);
      })
      .catch((err) => {
        if (active) setInitError(err instanceof Error ? err.message : String(err));
      });

    const unsub = hostBridge.subscribe({
      onState: (next) => {
        if (active) {
          setInitError(null);
          setSnapshot(next);
        }
      },
      onLevels: (lv) => {
        if (active) setLevels(lv);
      },
      onToast: (t) => {
        if (active) pushToast(t);
      }
    });

    return () => {
      active = false;
      unsub();
    };
  }, [pushToast]);

  useEffect(() => {
    if (!snapshot) return;
    const apply = () => {
      const resolved = resolveEffectiveTheme(snapshot.settings.theme);
      document.documentElement.setAttribute("data-theme", resolved);
    };
    apply();

    if (snapshot.settings.theme === "System") {
      const mq = window.matchMedia("(prefers-color-scheme: dark)");
      mq.addEventListener("change", apply);
      return () => mq.removeEventListener("change", apply);
    }
  }, [snapshot?.settings.theme]);

  const runAction = async (action: string, payload?: Record<string, unknown>) => {
    setBusy(true);
    try {
      const result = await hostBridge.invoke<EngineSnapshot>(action, payload);
      if (result && typeof result === "object" && "outputA" in result) {
        setSnapshot(result);
      }
    } catch (err) {
      pushToast({
        id: `${Date.now()}`,
        kind: "error",
        title: "خطا در انجام عملیات",
        detail: err instanceof Error ? err.message : String(err)
      });
    } finally {
      setBusy(false);
    }
  };

  if (!snapshot) {
    return (
      <main className="app-shell">
        <div className="khs-card" style={{ display: "grid", gap: 16 }}>
          <div>
            {initError
              ? `خطا در ارتباط با موتور صوتی: ${initError}`
              : "در حال آماده‌سازی موتور صوتی..."}
          </div>
          {initError && (
            <div>
              <button
                type="button"
                className="khs-button khs-button--primary"
                onClick={loadInitialState}
              >
                تلاش مجدد
              </button>
            </div>
          )}
        </div>
      </main>
    );
  }

  const cycleTheme = () => {
    const order: ThemeMode[] = ["Light", "Dark", "System"];
    const next = order[(order.indexOf(snapshot.settings.theme) + 1) % order.length];
    runAction("setTheme", { theme: next });
  };

  const handleVolumeChange = (channel: "A" | "B", volume: number) => {
    // Optimistic smooth slider update
    setSnapshot((prev) => {
      if (!prev) return prev;
      return {
        ...prev,
        outputA: channel === "A" ? { ...prev.outputA, volumePercent: volume } : prev.outputA,
        outputB: channel === "B" ? { ...prev.outputB, volumePercent: volume } : prev.outputB
      };
    });
    hostBridge.invoke("setVolume", { channel, volume }).catch(() => {});
  };

  const handleDelayChange = (channel: "A" | "B", delayMs: number) => {
    setSnapshot((prev) => {
      if (!prev) return prev;
      return {
        ...prev,
        outputA: channel === "A" ? { ...prev.outputA, delayMs } : prev.outputA,
        outputB: channel === "B" ? { ...prev.outputB, delayMs } : prev.outputB
      };
    });
    hostBridge.invoke("setDelay", { channel, delayMs }).catch(() => {});
  };

  return (
    <main className="app-shell">
      <TopBar
        mode={snapshot.mode}
        theme={snapshot.settings.theme}
        virtualDriverAvailable={snapshot.virtualDriverAvailable}
        onModeChange={(mode: RoutingMode) => runAction("setMode", { mode })}
        onCycleTheme={cycleTheme}
        onOpenSettings={() => setSettingsOpen(true)}
        onMinimizeToTray={() => hostBridge.invoke("minimizeToTray")}
      />

      <StatusHeroCard
        snapshot={snapshot}
        levels={levels}
        busy={busy}
        onToggle={() => runAction("toggle")}
        onSyncTest={() => hostBridge.invoke("syncTest")}
        onSwap={() => runAction("swapOutputs")}
      />

      <section className="outputs-grid" aria-label="خروجی‌های صدا">
        <OutputCard
          channel="A"
          mode={snapshot.mode}
          isRunning={snapshot.isRunning}
          runtime={snapshot.outputA}
          peakLevel={levels.peakA}
          devices={snapshot.devices}
          otherSelectedDeviceId={snapshot.outputB.deviceId}
          activeVirtualDeviceId={snapshot.activeVirtualDeviceId}
          onSelectDevice={(deviceId) => runAction("setOutputDevice", { channel: "A", deviceId })}
          onVolumeChange={(v) => handleVolumeChange("A", v)}
          onToggleMute={() => runAction("setMuted", { channel: "A", muted: !snapshot.outputA.muted })}
          onDelayChange={(ms) => handleDelayChange("A", ms)}
        />

        <OutputCard
          channel="B"
          mode={snapshot.mode}
          isRunning={snapshot.isRunning}
          runtime={snapshot.outputB}
          peakLevel={levels.peakB}
          devices={snapshot.devices}
          otherSelectedDeviceId={snapshot.outputA.deviceId}
          activeVirtualDeviceId={snapshot.activeVirtualDeviceId}
          onSelectDevice={(deviceId) => runAction("setOutputDevice", { channel: "B", deviceId })}
          onVolumeChange={(v) => handleVolumeChange("B", v)}
          onToggleMute={() => runAction("setMuted", { channel: "B", muted: !snapshot.outputB.muted })}
          onDelayChange={(ms) => handleDelayChange("B", ms)}
        />
      </section>

      <SmartBanner
        snapshot={snapshot}
        onRestoreDefault={() => runAction("restoreDefaultDevice")}
        onRefreshDevices={() => runAction("refreshDevices")}
        onOpenExternalUrl={(url) => hostBridge.invoke("openExternalUrl", { url })}
        onSwitchToMirror={() => runAction("setMode", { mode: "LoopbackMirror" })}
      />

      <SettingsDrawer
        open={settingsOpen}
        snapshot={snapshot}
        onClose={() => setSettingsOpen(false)}
        onSetMode={(mode) => runAction("setMode", { mode })}
        onUpdateSettings={(payload) => runAction("updateSettings", payload)}
        onApplyPreset={(presetId) => runAction("applyPreset", { presetId })}
        onSavePreset={(name) => runAction("savePreset", { name })}
        onDeletePreset={(presetId) => runAction("deletePreset", { presetId })}
      />

      <ToastContainer
        toasts={toasts}
        onDismiss={(id) => setToasts((prev) => prev.filter((t) => t.id !== id))}
      />
    </main>
  );
}

export default App;
