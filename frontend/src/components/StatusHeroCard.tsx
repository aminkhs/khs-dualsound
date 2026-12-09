import { ArrowLeftRight, Play, Radio, Square } from "lucide-react";
import type { EngineSnapshot, LevelMeterPayload } from "../types/bridge";

interface StatusHeroCardProps {
  snapshot: EngineSnapshot;
  levels: LevelMeterPayload;
  busy: boolean;
  onToggle: () => void;
  onSyncTest: () => void;
  onSwap: () => void;
}

export function StatusHeroCard({
  snapshot,
  levels,
  busy,
  onToggle,
  onSyncTest,
  onSwap
}: StatusHeroCardProps) {
  const isReconnecting =
    snapshot.isRunning &&
    (snapshot.outputA.connectionState === "Reconnecting" ||
      snapshot.outputB.connectionState === "Reconnecting");

  const pillClass = !snapshot.isRunning
    ? "status-pill"
    : isReconnecting
      ? "status-pill status-pill--reconnecting"
      : "status-pill status-pill--active";

  const avgActivity = Math.min(1, Math.max(levels.peakA, levels.peakB));
  const barHeights = [
    22 + avgActivity * 78,
    35 + levels.peakA * 65,
    18 + avgActivity * 82,
    30 + levels.peakB * 70,
    20 + avgActivity * 60
  ];

  const srKhz = (snapshot.captureSampleRate / 1000).toFixed(1).replace(/\.0$/, "");

  return (
    <section className="hero-dark-card" aria-label="وضعیت پخش دوگانه">
      <div className="hero-status-col">
        <div className="status-row">
          <span className={pillClass}>
            <span className="status-dot" aria-hidden="true" />
            {snapshot.statusText}
          </span>

          {snapshot.isRunning && (
            <div className="hero-wave-bars" aria-hidden="true">
              {barHeights.map((h, idx) => (
                <span
                  key={idx}
                  className="hero-wave-bar"
                  style={{ height: `${Math.round(h)}%` }}
                />
              ))}
            </div>
          )}
        </div>

        <h2 className="hero-headline">
          {snapshot.isRunning
            ? "صدا همزمان روی هر دو خروجی پخش می‌شود"
            : "آماده برای پخش همزمان روی دو دستگاه"}
        </h2>

        <div className="hero-telemetry">
          <span className="tech-chip">{srKhz} kHz</span>
          <span className="tech-chip">Buffer {snapshot.bufferMs} ms</span>
          <span className="tech-chip">
            {snapshot.mode === "VirtualHub" ? "Virtual Hub" : "WASAPI Loopback"}
          </span>
        </div>
      </div>

      <div className="hero-actions-col">
        <button
          type="button"
          className="khs-button khs-button--primary hero-cta-btn"
          disabled={busy}
          onClick={onToggle}
        >
          {snapshot.isRunning ? (
            <>
              <Square size={18} fill="currentColor" />
              توقف پخش دوگانه
            </>
          ) : (
            <>
              <Play size={18} fill="currentColor" />
              شروع پخش دوگانه
            </>
          )}
        </button>

        <button
          type="button"
          className="hero-secondary-btn"
          disabled={!snapshot.isRunning || busy}
          onClick={onSyncTest}
          title="ارسال یک پالس کوتاه همزمان برای تنظیم دقیق تأخیر با گوش"
        >
          <Radio size={17} />
          تست همگام‌سازی
        </button>

        <button
          type="button"
          className="hero-secondary-btn"
          disabled={busy}
          onClick={onSwap}
          title="جابجایی خروجی اول و دوم"
        >
          <ArrowLeftRight size={17} />
          جابجایی A ↔ B
        </button>
      </div>
    </section>
  );
}
