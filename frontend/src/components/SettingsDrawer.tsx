import { useEffect, useState } from "react";
import { Plus, Trash2, X } from "lucide-react";
import type { EngineSnapshot, RoutingMode, ThemeMode } from "../types/bridge";

interface SettingsDrawerProps {
  open: boolean;
  snapshot: EngineSnapshot;
  onClose: () => void;
  onSetMode: (mode: RoutingMode) => void;
  onUpdateSettings: (payload: {
    bufferMs: number;
    virtualDeviceId: string | null;
    theme: ThemeMode;
    startWithWindows: boolean;
    globalHotkeyEnabled: boolean;
    globalHotkey: string;
  }) => void;
  onApplyPreset: (presetId: string) => void;
  onSavePreset: (name: string) => void;
  onDeletePreset: (presetId: string) => void;
}

export function SettingsDrawer({
  open,
  snapshot,
  onClose,
  onSetMode,
  onUpdateSettings,
  onApplyPreset,
  onSavePreset,
  onDeletePreset
}: SettingsDrawerProps) {
  const s = snapshot.settings;
  const [bufferMs, setBufferMs] = useState(s.bufferMs);
  const [virtualDeviceId, setVirtualDeviceId] = useState(s.virtualDeviceId ?? "");
  const [theme, setTheme] = useState<ThemeMode>(s.theme);
  const [startWithWindows, setStartWithWindows] = useState(s.startWithWindows);
  const [hotkeyEnabled, setHotkeyEnabled] = useState(s.globalHotkeyEnabled);
  const [hotkey, setHotkey] = useState(s.globalHotkey);
  const [presetName, setPresetName] = useState("");

  useEffect(() => {
    setBufferMs(s.bufferMs);
    setVirtualDeviceId(s.virtualDeviceId ?? snapshot.activeVirtualDeviceId ?? "");
    setTheme(s.theme);
    setStartWithWindows(s.startWithWindows);
    setHotkeyEnabled(s.globalHotkeyEnabled);
    setHotkey(s.globalHotkey);
  }, [s, snapshot.activeVirtualDeviceId, open]);

  useEffect(() => {
    if (!open) return;
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === "Escape") onClose();
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [open, onClose]);

  if (!open) return null;

  const commitSettings = (overrides?: Partial<{
    bufferMs: number;
    virtualDeviceId: string;
    theme: ThemeMode;
    startWithWindows: boolean;
    hotkeyEnabled: boolean;
    hotkey: string;
  }>) => {
    onUpdateSettings({
      bufferMs: overrides?.bufferMs ?? bufferMs,
      virtualDeviceId: (overrides?.virtualDeviceId ?? virtualDeviceId) || null,
      theme: overrides?.theme ?? theme,
      startWithWindows: overrides?.startWithWindows ?? startWithWindows,
      globalHotkeyEnabled: overrides?.hotkeyEnabled ?? hotkeyEnabled,
      globalHotkey: overrides?.hotkey ?? hotkey
    });
  };

  return (
    <div
      className="drawer-backdrop"
      role="dialog"
      aria-modal="true"
      aria-label="تنظیمات KHS DualSound"
      onClick={(e) => {
        if (e.target === e.currentTarget) onClose();
      }}
    >
      <div className="drawer-panel">
        <div className="drawer-header">
          <h2 className="drawer-title">تنظیمات پیشرفته</h2>
          <button type="button" className="icon-btn" onClick={onClose} aria-label="بستن تنظیمات">
            <X size={18} />
          </button>
        </div>

        {/* Routing Mode */}
        <section className="drawer-section">
          <h3 className="drawer-section-title">حالت مسیریابی صدا</h3>
          <div className="mode-switch-pill" style={{ width: "fit-content" }}>
            <button
              type="button"
              className="mode-switch-btn"
              aria-pressed={snapshot.mode === "VirtualHub"}
              onClick={() => onSetMode("VirtualHub")}
            >
              هاب مجازی (حرفه‌ای)
            </button>
            <button
              type="button"
              className="mode-switch-btn"
              aria-pressed={snapshot.mode === "LoopbackMirror"}
              onClick={() => onSetMode("LoopbackMirror")}
            >
              آینه‌ای (بدون درایور)
            </button>
          </div>
          <p className="helper-note">
            <strong>هاب مجازی:</strong> کنترل مستقل ولوم، Mute و تأخیر برای هر دو خروجی + بازیابی خودکار صدای ویندوز.
            <br />
            <strong>آینه‌ای:</strong> بدون نیاز به نصب درایور؛ صدای خروجی اول روی دوم تکرار می‌شود.
          </p>
        </section>

        {/* Virtual Hub Device */}
        <section className="drawer-section">
          <h3 className="drawer-section-title">دستگاه هاب مجازی</h3>
          <select
            className="khs-field"
            value={virtualDeviceId}
            disabled={snapshot.virtualDevices.length === 0}
            onChange={(e) => {
              setVirtualDeviceId(e.target.value);
              commitSettings({ virtualDeviceId: e.target.value });
            }}
          >
            {snapshot.virtualDevices.length === 0 ? (
              <option value="">درایور مجازی شناسایی نشد</option>
            ) : (
              snapshot.virtualDevices.map((v) => (
                <option key={v.id} value={v.id}>
                  {v.name} {v.isVbCable ? "(پیشنهادی)" : ""}
                </option>
              ))
            )}
          </select>
        </section>

        {/* Audio Buffer Latency */}
        <section className="drawer-section">
          <h3 className="drawer-section-title">اندازه بافر موتور صوتی</h3>
          <div className="mini-pill-group">
            {[10, 20, 30].map((ms) => (
              <button
                key={ms}
                type="button"
                className="khs-button khs-button--outline"
                style={{
                  minHeight: 44,
                  padding: "8px 16px",
                  background: bufferMs === ms ? "var(--khs-lime)" : undefined,
                  color: bufferMs === ms ? "#161715" : undefined,
                  borderColor: bufferMs === ms ? "transparent" : undefined
                }}
                onClick={() => {
                  setBufferMs(ms);
                  commitSettings({ bufferMs: ms });
                }}
              >
                <span className="tech-text">{ms} ms</span>
              </button>
            ))}
          </div>
          <p className="helper-note">
            مقدار 20ms تعادل بهینه بین تأخیر کم و پایداری در پخش دو هدفون بلوتوث است.
          </p>
        </section>

        {/* Appearance & Windows Integration */}
        <section className="drawer-section">
          <h3 className="drawer-section-title">ظاهر و یکپارچگی ویندوز</h3>

          <div className="toggle-row">
            <label htmlFor="theme-select" className="control-label">
              تم برنامه
            </label>
            <select
              id="theme-select"
              className="khs-field"
              style={{ width: "auto", minWidth: 160 }}
              value={theme}
              onChange={(e) => {
                const next = e.target.value as ThemeMode;
                setTheme(next);
                commitSettings({ theme: next });
              }}
            >
              <option value="Light">روشن</option>
              <option value="Dark">تاریک</option>
              <option value="System">هماهنگ با ویندوز</option>
            </select>
          </div>

          <div className="toggle-row">
            <span className="control-label">اجرای خودکار هنگام روشن شدن ویندوز</span>
            <button
              type="button"
              role="switch"
              aria-checked={startWithWindows}
              className="khs-switch"
              onClick={() => {
                const next = !startWithWindows;
                setStartWithWindows(next);
                commitSettings({ startWithWindows: next });
              }}
            >
              <span className="khs-switch-thumb" />
            </button>
          </div>

          <div className="toggle-row">
            <span className="control-label">کلید میانبر سراسری (شروع / توقف)</span>
            <button
              type="button"
              role="switch"
              aria-checked={hotkeyEnabled}
              className="khs-switch"
              onClick={() => {
                const next = !hotkeyEnabled;
                setHotkeyEnabled(next);
                commitSettings({ hotkeyEnabled: next });
              }}
            >
              <span className="khs-switch-thumb" />
            </button>
          </div>

          {hotkeyEnabled && (
            <select
              className="khs-field"
              value={hotkey}
              onChange={(e) => {
                setHotkey(e.target.value);
                commitSettings({ hotkey: e.target.value });
              }}
            >
              <option value="Ctrl+Alt+D">Ctrl + Alt + D</option>
              <option value="Ctrl+Shift+D">Ctrl + Shift + D</option>
              <option value="Ctrl+Alt+S">Ctrl + Alt + S</option>
            </select>
          )}
        </section>

        {/* Presets */}
        <section className="drawer-section">
          <h3 className="drawer-section-title">پروفایل‌های آماده</h3>
          <div style={{ display: "grid", gap: 8 }}>
            {s.presets.map((p) => (
              <div key={p.id} className="preset-item">
                <div>
                  <div style={{ fontWeight: 600, fontSize: 13 }}>{p.name}</div>
                  <div className="helper-note tech-text">
                    A: {p.outputAVolume}% ({p.outputADelayMs}ms) • B: {p.outputBVolume}% ({p.outputBDelayMs}ms)
                  </div>
                </div>
                <div className="mini-pill-group">
                  <button type="button" className="mini-pill-btn" onClick={() => onApplyPreset(p.id)}>
                    اعمال
                  </button>
                  {!p.isBuiltIn && (
                    <button
                      type="button"
                      className="mini-pill-btn"
                      aria-label={`حذف پروفایل ${p.name}`}
                      onClick={() => onDeletePreset(p.id)}
                    >
                      <Trash2 size={14} />
                    </button>
                  )}
                </div>
              </div>
            ))}
          </div>

          <div className="preset-save-row">
            <input
              type="text"
              className="khs-field"
              placeholder="نام پروفایل جدید..."
              value={presetName}
              onChange={(e) => setPresetName(e.target.value)}
            />
            <button
              type="button"
              className="khs-button khs-button--primary"
              disabled={!presetName.trim()}
              onClick={() => {
                onSavePreset(presetName.trim());
                setPresetName("");
              }}
            >
              <Plus size={16} />
              ذخیره
            </button>
          </div>
        </section>
      </div>
    </div>
  );
}
