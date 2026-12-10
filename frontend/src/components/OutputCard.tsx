import {
  Bluetooth,
  Clock,
  Headphones,
  Monitor,
  Speaker,
  Usb,
  Volume2,
  VolumeX
} from "lucide-react";
import type {
  AudioDeviceInfo,
  ChannelConnectionState,
  DeviceKind,
  OutputRuntimeState,
  RoutingMode
} from "../types/bridge";

interface OutputCardProps {
  channel: "A" | "B";
  mode: RoutingMode;
  isRunning: boolean;
  runtime: OutputRuntimeState;
  peakLevel: number;
  devices: AudioDeviceInfo[];
  otherSelectedDeviceId?: string | null;
  activeVirtualDeviceId?: string | null;
  onSelectDevice: (deviceId: string) => void;
  onVolumeChange: (volume: number) => void;
  onToggleMute: () => void;
  onDelayChange: (delayMs: number) => void;
}

function getKindIcon(kind?: DeviceKind) {
  switch (kind) {
    case "Bluetooth":
      return Bluetooth;
    case "WiredHeadphones":
      return Headphones;
    case "Usb":
      return Usb;
    case "Hdmi":
      return Monitor;
    default:
      return Speaker;
  }
}

function getConnectionChip(state: ChannelConnectionState, isRunning: boolean) {
  if (!isRunning) {
    return state === "Error"
      ? { label: "دسترس‌پذیر نیست", cls: "conn-chip conn-chip--error" }
      : { label: "آماده", cls: "conn-chip" };
  }
  switch (state) {
    case "Connected":
      return { label: "متصل", cls: "conn-chip conn-chip--connected" };
    case "Reconnecting":
      return { label: "در حال اتصال مجدد...", cls: "conn-chip conn-chip--reconnecting" };
    case "Error":
      return { label: "قطع شده", cls: "conn-chip conn-chip--error" };
    default:
      return { label: "آماده", cls: "conn-chip" };
  }
}

export function OutputCard({
  channel,
  mode,
  isRunning,
  runtime,
  peakLevel,
  devices,
  otherSelectedDeviceId,
  activeVirtualDeviceId,
  onSelectDevice,
  onVolumeChange,
  onToggleMute,
  onDelayChange
}: OutputCardProps) {
  const isA = channel === "A";
  const selectedDevice = devices.find((d) => d.id === runtime.deviceId);
  const KindIcon = getKindIcon(selectedDevice?.kind);
  const chip = getConnectionChip(runtime.connectionState, isRunning);

  const selectableDevices = devices.filter(
    (d) =>
      !(mode === "VirtualHub" && activeVirtualDeviceId && d.id === activeVirtualDeviceId) &&
      !d.isVirtual
  );

  const hasValidSelection = Boolean(
    runtime.deviceId && selectableDevices.some((d) => d.id === runtime.deviceId)
  );

  const maxVolume = isA && mode === "LoopbackMirror" ? 100 : 120;
  const volPercent = Math.min(runtime.volumePercent, maxVolume);
  const volFillRatio = (volPercent / maxVolume) * 100;

  const delayDisabled = !runtime.delayControllable;
  const delayFillRatio = (runtime.delayMs / 500) * 100;
  const meterPct = Math.round(Math.min(1, Math.max(0, peakLevel)) * 100);
  const srKhz = ((runtime.sampleRate || selectedDevice?.sampleRate || 48000) / 1000)
    .toFixed(1)
    .replace(/\.0$/, "");
  const chLabel = (selectedDevice?.channels ?? 2) === 1 ? "Mono" : "Stereo";

  return (
    <article className="output-card" aria-label={isA ? "تنظیمات خروجی اول" : "تنظیمات خروجی دوم"}>
      <div className="output-card-header">
        <span className={`channel-pill ${isA ? "channel-pill--a" : "channel-pill--b"}`}>
          {isA ? "خروجی اول (A)" : "خروجی دوم (B)"}
        </span>
        <span className={chip.cls}>{chip.label}</span>
      </div>

      <div className="device-select-group">
        <label htmlFor={`device-select-${channel}`} className="control-label">
          دستگاه پخش
        </label>
        <div className="device-select-wrap">
          <span className="device-kind-icon" aria-hidden="true">
            <KindIcon size={18} />
          </span>
          <select
            id={`device-select-${channel}`}
            className="khs-field device-select"
            value={hasValidSelection ? (runtime.deviceId ?? "") : ""}
            onChange={(e) => onSelectDevice(e.target.value)}
          >
            {selectableDevices.length === 0 && <option value="">هیچ دستگاهی یافت نشد</option>}
            {selectableDevices.length > 0 && !hasValidSelection && (
              <option value="" disabled>
                {selectableDevices.length < 2
                  ? "دستگاه خروجی دوم متصل نیست..."
                  : "دستگاه خروجی را انتخاب کنید..."}
              </option>
            )}
            {selectableDevices.map((dev) => {
              const isTakenByOther = dev.id === otherSelectedDeviceId;
              return (
                <option key={dev.id} value={dev.id} disabled={isTakenByOther}>
                  {dev.name} {isTakenByOther ? "(انتخاب‌شده در خروجی دیگر)" : ""}
                </option>
              );
            })}
          </select>
        </div>
        <div className="device-meta-row">
          <span>
            {selectedDevice?.isBluetooth
              ? "اتصال بلوتوث"
              : selectedDevice?.kind === "Usb"
                ? "خروجی USB"
                : selectedDevice?.kind === "WiredHeadphones"
                  ? "هدفون سیمی"
                  : "خروجی صدای سیستم"}
          </span>
          <span className="tech-text">
            {srKhz} kHz • {chLabel}
          </span>
        </div>
      </div>

      {/* Live Peak Meter */}
      <div className="meter-track" aria-label="تراز زنده صدا" role="progressbar" aria-valuenow={meterPct} aria-valuemin={0} aria-valuemax={100}>
        <div className="meter-fill" style={{ width: `${meterPct}%` }} />
      </div>

      {/* Volume Control */}
      <div className="control-block">
        <div className="control-header">
          <span className="control-label">
            <Volume2 size={15} />
            ولوم خروجی
          </span>
          <span className="control-value">{runtime.muted ? "Mute" : `${volPercent}%`}</span>
        </div>
        <div className="slider-row">
          <input
            type="range"
            className="khs-range"
            min={0}
            max={maxVolume}
            step={1}
            value={volPercent}
            aria-label={`ولوم ${isA ? "خروجی اول" : "خروجی دوم"}`}
            style={{
              background: `linear-gradient(to left, var(--khs-lime) ${volFillRatio}%, var(--khs-surface-alt) ${volFillRatio}%)`
            }}
            onChange={(e) => onVolumeChange(Number(e.target.value))}
          />
          <button
            type="button"
            className={`mute-btn ${runtime.muted ? "mute-btn--active" : ""}`}
            onClick={onToggleMute}
            aria-pressed={runtime.muted}
            aria-label={runtime.muted ? "وصل صدا" : "بی‌صدا کردن"}
            title={runtime.muted ? "وصل صدا" : "بی‌صدا (Mute)"}
          >
            {runtime.muted ? <VolumeX size={18} /> : <Volume2 size={18} />}
          </button>
        </div>
        {isA && mode === "LoopbackMirror" && (
          <p className="helper-note">
            در حالت آینه‌ای، تغییر ولوم یا بی‌صدا کردن خروجی اول مستقیماً روی خروجی دوم هم اثر می‌گذارد.
          </p>
        )}
      </div>

      {/* Delay Sync Control */}
      <div className="control-block">
        <div className="control-header">
          <span className="control-label">
            <Clock size={15} />
            تأخیر همگام‌سازی (Delay)
          </span>
          <span className="control-value">{delayDisabled ? "0 ms" : `${runtime.delayMs} ms`}</span>
        </div>

        <input
          type="range"
          className="khs-range"
          min={0}
          max={500}
          step={5}
          disabled={delayDisabled}
          value={delayDisabled ? 0 : runtime.delayMs}
          aria-label={`تأخیر ${isA ? "خروجی اول" : "خروجی دوم"}`}
          style={{
            background: delayDisabled
              ? "var(--khs-surface-alt)"
              : `linear-gradient(to left, var(--khs-lime) ${delayFillRatio}%, var(--khs-surface-alt) ${delayFillRatio}%)`
          }}
          onChange={(e) => onDelayChange(Number(e.target.value))}
        />

        <div className="delay-actions">
          <div className="mini-pill-group">
            <button
              type="button"
              className="mini-pill-btn"
              disabled={delayDisabled || runtime.delayMs <= 0}
              onClick={() => onDelayChange(Math.max(0, runtime.delayMs - 5))}
            >
              <span className="tech-text">-5 ms</span>
            </button>
            <button
              type="button"
              className="mini-pill-btn"
              disabled={delayDisabled || runtime.delayMs >= 500}
              onClick={() => onDelayChange(Math.min(500, runtime.delayMs + 5))}
            >
              <span className="tech-text">+5 ms</span>
            </button>
            <button
              type="button"
              className="mini-pill-btn"
              disabled={delayDisabled || runtime.delayMs === 0}
              onClick={() => onDelayChange(0)}
            >
              صفر
            </button>
          </div>

          <button
            type="button"
            className="mini-pill-btn"
            disabled={delayDisabled}
            onClick={() => onDelayChange(150)}
            title="اعمال تأخیر پیشنهادی برای همگام‌سازی هدفون سیمی با بلوتوث"
          >
            بلوتوث (<span className="tech-text">+150ms</span>)
          </button>
        </div>

        {delayDisabled && (
          <p className="helper-note">
            در حالت آینه‌ای، تأخیر فقط روی خروجی دوم قابل تنظیم است. برای کنترل تأخیر هر دو خروجی از «هاب مجازی» استفاده کنید.
          </p>
        )}
      </div>
    </article>
  );
}
