import { useState } from "react";
import {
  Bluetooth,
  Laptop,
  Music,
  Pause,
  Pencil,
  Play,
  Radio,
  RefreshCw,
  Smartphone,
  Speaker,
  Square,
  Volume2,
  VolumeX,
  Wifi
} from "lucide-react";
import type {
  RadarPeer,
  SyncContentMode,
  SyncSnapshot,
  SyncTransportMode
} from "../types/bridge";

interface SyncRadarViewProps {
  sync: SyncSnapshot;
  busy: boolean;
  onRefreshRadar: () => void;
  onSetDeviceName: (name: string) => void;
  onSetTransport: (transport: SyncTransportMode) => void;
  onStartHost: (contentMode: SyncContentMode) => void;
  onStopSync: () => void;
  onPickTrack: () => void;
  onPlay: () => void;
  onPause: () => void;
  onSeek: (posMs: number) => void;
  onSyncPulse: () => void;
  onJoinPeer: (peer: RadarPeer) => void;
  onJoinManualIp: (ip: string) => void;
  onSetOffset: (offsetMs: number) => void;
  onSetVolume: (vol: number) => void;
  onSetMuted: (muted: boolean) => void;
}

function formatTime(ms: number): string {
  const totalSec = Math.max(0, Math.floor(ms / 1000));
  const m = Math.floor(totalSec / 60);
  const s = totalSec % 60;
  return `${m}:${s.toString().padStart(2, "0")}`;
}

function formatOffsetMs(ms: number): string {
  if (ms > 0) return `+${ms} ms`;
  return `${ms} ms`;
}

interface SyncDelayControlProps {
  offsetMs: number;
  role: "Host" | "Guest";
  contentMode: SyncContentMode;
  onSetOffset: (offsetMs: number) => void;
}

function SyncDelayControl({ offsetMs, role, contentMode, onSetOffset }: SyncDelayControlProps) {
  const clampOffset = (val: number) => Math.max(-1000, Math.min(1000, Math.round(val / 5) * 5));

  const helperText =
    contentMode === "Track"
      ? "اگر صدای این دستگاه جلوتر است مقدار را مثبت (+) و اگر عقب‌تر است منفی (−) کنید (اعمال لحظه‌ای)."
      : role === "Host"
        ? "در صدای زنده ویندوز، مقدار مثبت به ارسال استریم تأخیر اضافه می‌کند (برای تأخیر روی اسپیکر خود ویندوز از حالت آهنگ همزمان یا هاب مجازی استفاده کنید)."
        : "مقدار مثبت روی این دستگاه تأخیر ایجاد می‌کند؛ برای کمترین تأخیر روی ۰ بگذارید.";

  return (
    <div className="control-block">
      <div className="control-header">
        <span className="control-label">تنظیم تأخیر همگام‌سازی (Delay)</span>
        <span className="control-value">{formatOffsetMs(offsetMs)}</span>
      </div>
      <input
        type="range"
        className="khs-range"
        min={-1000}
        max={1000}
        step={5}
        value={offsetMs}
        onChange={(e) => onSetOffset(clampOffset(Number(e.target.value)))}
      />
      <div className="delay-actions">
        <div className="mini-pill-group">
          <button type="button" className="mini-pill-btn" onClick={() => onSetOffset(clampOffset(offsetMs - 50))}>
            <span className="tech-text">-50 ms</span>
          </button>
          <button type="button" className="mini-pill-btn" onClick={() => onSetOffset(clampOffset(offsetMs - 10))}>
            <span className="tech-text">-10 ms</span>
          </button>
          <button type="button" className="mini-pill-btn" onClick={() => onSetOffset(0)}>
            صفر
          </button>
          <button type="button" className="mini-pill-btn" onClick={() => onSetOffset(clampOffset(offsetMs + 10))}>
            <span className="tech-text">+10 ms</span>
          </button>
          <button type="button" className="mini-pill-btn" onClick={() => onSetOffset(clampOffset(offsetMs + 50))}>
            <span className="tech-text">+50 ms</span>
          </button>
        </div>
      </div>
      <p className="helper-note" style={{ marginTop: 6 }}>{helperText}</p>
    </div>
  );
}

export function SyncRadarView({
  sync,
  busy,
  onRefreshRadar,
  onSetDeviceName,
  onSetTransport,
  onStartHost,
  onStopSync,
  onPickTrack,
  onPlay,
  onPause,
  onSeek,
  onSyncPulse,
  onJoinPeer,
  onJoinManualIp,
  onSetOffset,
  onSetVolume,
  onSetMuted
}: SyncRadarViewProps) {
  const [editingName, setEditingName] = useState(false);
  const [nameDraft, setNameDraft] = useState(sync.deviceName);
  const [manualIp, setManualIp] = useState("");
  const [showManualIp, setShowManualIp] = useState(false);

  const commitName = () => {
    const trimmed = nameDraft.trim();
    if (trimmed) {
      onSetDeviceName(trimmed);
    }
    setEditingName(false);
  };

  // Position peer nodes cleanly in concentric orbit angles around the radar center
  const peerPositions = sync.radarPeers.map((peer, idx) => {
    const total = Math.max(1, sync.radarPeers.length);
    const angleDeg = (idx * (360 / total)) - 65;
    const rad = (angleDeg * Math.PI) / 180;
    const radiusPct = idx % 2 === 0 ? 34 : 41;
    const xPct = 50 + Math.cos(rad) * radiusPct;
    const yPct = 50 + Math.sin(rad) * radiusPct;
    return { peer, xPct, yPct };
  });

  return (
    <div style={{ display: "grid", gap: "var(--khs-space-4)" }}>
      {/* Transport Header Card */}
      <section className="output-card" style={{ padding: "16px 24px" }}>
        <div className="output-card-header" style={{ flexWrap: "wrap", gap: 12 }}>
          <div style={{ display: "flex", alignItems: "center", gap: 10 }}>
            <span className="channel-pill channel-pill--a">حالت اتصال همگام‌سازی</span>
            <div className="mode-switch-pill" role="group" aria-label="انتخاب بستر ارتباطی">
              <button
                type="button"
                className="mode-switch-btn"
                aria-pressed={sync.transport === "Wifi"}
                onClick={() => onSetTransport("Wifi")}
              >
                <span style={{ display: "inline-flex", alignItems: "center", gap: 6 }}>
                  <Wifi size={14} />
                  وای‌فای / هات‌اسپات (پیشنهادی)
                </span>
              </button>
              <button
                type="button"
                className="mode-switch-btn"
                aria-pressed={sync.transport === "Bluetooth"}
                disabled={!sync.bluetoothAvailable}
                onClick={() => onSetTransport("Bluetooth")}
                title={sync.bluetoothAvailable ? "اتصال مستقیم بلوتوث" : "آداپتور بلوتوث روی سیستم شناسایی نشد"}
              >
                <span style={{ display: "inline-flex", alignItems: "center", gap: 6 }}>
                  <Bluetooth size={14} />
                  بلوتوث
                </span>
              </button>
            </div>
          </div>

          <div className="mini-pill-group">
            <button
              type="button"
              className="mini-pill-btn"
              onClick={() => setShowManualIp((v) => !v)}
            >
              اتصال دستی با IP
            </button>
            <button
              type="button"
              className="mini-pill-btn"
              onClick={onRefreshRadar}
              aria-label="بروزرسانی رادار"
            >
              <span style={{ display: "inline-flex", alignItems: "center", gap: 6 }}>
                <RefreshCw size={14} />
                جستجوی مجدد
              </span>
            </button>
          </div>
        </div>

        {showManualIp && (
          <div className="preset-save-row" style={{ marginTop: 6 }}>
            <input
              type="text"
              className="khs-field"
              dir="ltr"
              placeholder="192.168.1.50"
              value={manualIp}
              onChange={(e) => setManualIp(e.target.value)}
            />
            <button
              type="button"
              className="khs-button khs-button--primary"
              disabled={busy || !manualIp.trim()}
              onClick={() => onJoinManualIp(manualIp.trim())}
            >
              اتصال به میزبان
            </button>
          </div>
        )}
      </section>

      {/* SHAREit-Style Dark Radar Card */}
      <section className="radar-hero-card" aria-label="رادار دستگاه‌های اطراف">
        <div className="radar-stage">
          <div className="radar-ring radar-ring--1" aria-hidden="true" />
          <div className="radar-ring radar-ring--2" aria-hidden="true" />
          <div className="radar-ring radar-ring--3" aria-hidden="true" />
          <div className="radar-sweep" aria-hidden="true" />

          {/* Nearby Discovered Peers */}
          {peerPositions.map(({ peer, xPct, yPct }) => {
            const isHost = peer.role === "host";
            const PeerIcon = peer.platform === "windows" ? Laptop : Smartphone;
            return (
              <button
                key={`${peer.transport}-${peer.deviceId}`}
                type="button"
                className={`radar-peer-node ${isHost ? "radar-peer-node--host" : ""}`}
                style={{ left: `${xPct}%`, top: `${yPct}%` }}
                disabled={busy}
                onClick={() => onJoinPeer(peer)}
                title={isHost ? "کلیک کنید تا به این میزبان متصل شوید" : "در حال انتظار (برای میزبانی آماده است)"}
              >
                <span className="radar-peer-avatar">
                  <PeerIcon size={18} />
                </span>
                <span className="radar-peer-name">{peer.name}</span>
                <span className="radar-peer-tag">
                  {isHost ? "میزبان • اتصال" : "آماده • میزبان نیست"} • {peer.transport === "bluetooth" ? "BT" : "Wi-Fi"}
                </span>
              </button>
            );
          })}

          {/* Center Self Node + LocalSend-Style Rename Directly Below */}
          <div className="radar-center-node">
            <div className="radar-self-avatar">
              <Laptop size={22} />
            </div>
            <div className="radar-self-name">{sync.deviceName}</div>

            {!editingName ? (
              <button
                type="button"
                className="radar-rename-btn"
                onClick={() => {
                  setNameDraft(sync.deviceName);
                  setEditingName(true);
                }}
              >
                <Pencil size={12} />
                تغییر نام
              </button>
            ) : (
              <div className="radar-rename-form">
                <input
                  type="text"
                  className="khs-field"
                  style={{ minHeight: 36, padding: "6px 10px", fontSize: 13, width: 150 }}
                  value={nameDraft}
                  maxLength={36}
                  autoFocus
                  onChange={(e) => setNameDraft(e.target.value)}
                  onKeyDown={(e) => {
                    if (e.key === "Enter") commitName();
                    if (e.key === "Escape") setEditingName(false);
                  }}
                />
                <button
                  type="button"
                  className="khs-button khs-button--primary"
                  style={{ minHeight: 36, padding: "6px 12px", fontSize: 12 }}
                  onClick={commitName}
                >
                  ذخیره
                </button>
              </div>
            )}
          </div>
        </div>

        <div className="radar-footer-meta">
          <span>
            {sync.radarPeers.length === 0
              ? "در حال اسکن دستگاه‌های اطراف روی شبکه محلی..."
              : `${sync.radarPeers.length} دستگاه در رادار شناسایی شد — روی هر میزبان کلیک کنید`}
          </span>
          {sync.localIps.length > 0 && (
            <span className="tech-chip">IP: {sync.localIps[0]}</span>
          )}
        </div>
      </section>

      {/* Role Control Cards */}
      {sync.role === "Idle" && (
        <section className="outputs-grid">
          <article className="output-card">
            <div className="output-card-header">
              <span className="channel-pill channel-pill--a">میزبانی روی ویندوز (Host)</span>
            </div>
            <p className="helper-note">
              آهنگ انتخابی یا صدای زنده سیستم را همزمان به گوشی‌های اندرویدی و کامپیوترهای اطراف بفرستید.
            </p>
            <div style={{ display: "flex", gap: 10, flexWrap: "wrap" }}>
              <button
                type="button"
                className="khs-button khs-button--primary"
                disabled={busy}
                onClick={onPickTrack}
              >
                <Music size={17} />
                انتخاب آهنگ و میزبانی
              </button>
              <button
                type="button"
                className="khs-button khs-button--outline"
                disabled={busy}
                onClick={() => onStartHost("LiveSystemAudio")}
              >
                <Speaker size={17} />
                پخش زنده صدای ویندوز
              </button>
            </div>
          </article>

          <article className="output-card">
            <div className="output-card-header">
              <span className="channel-pill channel-pill--b">دریافت از گوشی یا PC دیگر (Guest)</span>
            </div>
            <p className="helper-note">
              کافی است روی گوشی یا سیستم دیگر حالت «میزبانی» را روشن کنید تا در رادار بالا ظاهر شود؛ سپس با یک کلیک متصل شوید.
            </p>
          </article>
        </section>
      )}

      {sync.role === "Host" && (
        <section className="output-card">
          <div className="output-card-header">
            <span className="channel-pill channel-pill--a">
              میزبان فعال • {sync.contentMode === "LiveSystemAudio" ? "صدای زنده ویندوز" : "پخش آهنگ همزمان"}
            </span>
            <button
              type="button"
              className="khs-button khs-button--outline"
              style={{ minHeight: 40, padding: "8px 16px" }}
              onClick={onStopSync}
            >
              <Square size={15} />
              توقف میزبانی
            </button>
          </div>

          <div className="delay-actions">
            <div className="mini-pill-group">
              <button type="button" className="mini-pill-btn" onClick={onPickTrack}>
                تغییر فایل آهنگ
              </button>
              <button
                type="button"
                className="mini-pill-btn"
                onClick={() => onStartHost("LiveSystemAudio")}
              >
                سوییچ به صدای زنده ویندوز
              </button>
              <button type="button" className="mini-pill-btn" onClick={onSyncPulse}>
                <Radio size={13} style={{ verticalAlign: "middle", marginInlineEnd: 4 }} />
                تست بوق همگام‌سازی
              </button>
            </div>
          </div>

          {sync.contentMode === "Track" && sync.currentTrack && (
            <div className="control-block">
              <div className="control-header">
                <span className="control-label">
                  <Music size={15} />
                  {sync.currentTrack.title}
                </span>
                <span className="control-value">
                  {formatTime(sync.positionMs)} / {formatTime(sync.currentTrack.durationMs)}
                </span>
              </div>

              <div className="slider-row">
                <button
                  type="button"
                  className="khs-button khs-button--primary"
                  style={{ minHeight: 44, padding: "8px 18px" }}
                  onClick={sync.isPlaying ? onPause : onPlay}
                >
                  {sync.isPlaying ? <Pause size={16} /> : <Play size={16} />}
                  {sync.isPlaying ? "توقف" : "پخش همزمان"}
                </button>
                <input
                  type="range"
                  className="khs-range"
                  min={0}
                  max={Math.max(1000, sync.currentTrack.durationMs)}
                  value={Math.min(sync.positionMs, sync.currentTrack.durationMs)}
                  onChange={(e) => onSeek(Number(e.target.value))}
                />
              </div>
            </div>
          )}

          <SyncDelayControl
            offsetMs={sync.syncOffsetMs}
            role="Host"
            contentMode={sync.contentMode}
            onSetOffset={onSetOffset}
          />

          <div className="control-block">
            <div className="control-header">
              <span className="control-label">دستگاه‌های متصل ({sync.guests.length})</span>
            </div>
            {sync.guests.length === 0 ? (
              <p className="helper-note">هنوز دستگاهی متصل نشده است؛ رادار گوشی اندرویدی را باز کنید.</p>
            ) : (
              <div style={{ display: "grid", gap: 8 }}>
                {sync.guests.map((g) => (
                  <div key={g.deviceId} className="preset-item">
                    <span style={{ fontWeight: 600, fontSize: 13 }}>
                      {g.name} ({g.platform === "android" ? "اندروید" : "ویندوز"})
                    </span>
                    <span className="tech-text" style={{ fontSize: 12 }}>
                      {g.transport.toUpperCase()}
                    </span>
                  </div>
                ))}
              </div>
            )}
          </div>
        </section>
      )}

      {sync.role === "Guest" && (
        <section className="output-card">
          <div className="output-card-header">
            <span className="channel-pill channel-pill--b">
              متصل به میزبان: {sync.connectedHostName}
            </span>
            <button
              type="button"
              className="khs-button khs-button--outline"
              style={{ minHeight: 40, padding: "8px 16px" }}
              onClick={onStopSync}
            >
              قطع اتصال
            </button>
          </div>

          <div className="device-meta-row">
            <span>
              {sync.contentMode === "LiveSystemAudio"
                ? "در حال دریافت صدای زنده میزبان"
                : sync.currentTrack
                  ? `آهنگ: ${sync.currentTrack.title}`
                  : "در انتظار انتخاب آهنگ توسط میزبان"}
            </span>
            <span className="tech-text">Ping: {sync.rttMs} ms</span>
          </div>

          <div className="control-block">
            <div className="control-header">
              <span className="control-label">
                <Volume2 size={15} />
                ولوم محلی
              </span>
              <span className="control-value">
                {sync.guestMuted ? "Mute" : `${sync.guestVolumePercent}%`}
              </span>
            </div>
            <div className="slider-row">
              <input
                type="range"
                className="khs-range"
                min={0}
                max={120}
                value={sync.guestVolumePercent}
                onChange={(e) => onSetVolume(Number(e.target.value))}
              />
              <button
                type="button"
                className={`mute-btn ${sync.guestMuted ? "mute-btn--active" : ""}`}
                onClick={() => onSetMuted(!sync.guestMuted)}
              >
                {sync.guestMuted ? <VolumeX size={18} /> : <Volume2 size={18} />}
              </button>
            </div>
          </div>

          <SyncDelayControl
            offsetMs={sync.syncOffsetMs}
            role="Guest"
            contentMode={sync.contentMode}
            onSetOffset={onSetOffset}
          />
        </section>
      )}
    </div>
  );
}
