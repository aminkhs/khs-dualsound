import { Moon, Settings, Sun, Minimize2, Monitor } from "lucide-react";
import type { RoutingMode, ThemeMode } from "../types/bridge";

interface TopBarProps {
  mode: RoutingMode;
  theme: ThemeMode;
  virtualDriverAvailable: boolean;
  onModeChange: (mode: RoutingMode) => void;
  onCycleTheme: () => void;
  onOpenSettings: () => void;
  onMinimizeToTray: () => void;
}

export function TopBar({
  mode,
  theme,
  virtualDriverAvailable,
  onModeChange,
  onCycleTheme,
  onOpenSettings,
  onMinimizeToTray
}: TopBarProps) {
  const themeLabel =
    theme === "Dark" ? "تم تاریک" : theme === "Light" ? "تم روشن" : "هماهنگ با ویندوز";

  const ThemeIcon = theme === "Dark" ? Moon : theme === "Light" ? Sun : Monitor;

  return (
    <header className="topbar">
      <div className="topbar-brand-group">
        <div className="khs-logo-mark" lang="en" dir="ltr">
          khs.
        </div>
        <div className="app-title-wrap">
          <h1 className="app-title">صدای دوگانه</h1>
          <span
            className={`mode-badge ${mode === "VirtualHub" ? "mode-badge--hub" : "mode-badge--mirror"}`}
          >
            {mode === "VirtualHub" ? "هاب مجازی" : "آینه‌ای"}
          </span>
        </div>
      </div>

      <div className="topbar-actions">
        <div className="mode-switch-pill" role="group" aria-label="انتخاب حالت مسیریابی صدا">
          <button
            type="button"
            className="mode-switch-btn"
            aria-pressed={mode === "VirtualHub"}
            onClick={() => onModeChange("VirtualHub")}
            title={
              virtualDriverAvailable
                ? "کنترل کامل ولوم و تأخیر برای هر دو خروجی"
                : "نیازمند درایور صوتی مجازی (مثل VB-Cable)"
            }
          >
            هاب مجازی
          </button>
          <button
            type="button"
            className="mode-switch-btn"
            aria-pressed={mode === "LoopbackMirror"}
            onClick={() => onModeChange("LoopbackMirror")}
            title="آماده به کار بدون نصب درایور"
          >
            آینه‌ای
          </button>
        </div>

        <button
          type="button"
          className="icon-btn"
          onClick={onCycleTheme}
          aria-label={`تغییر تم (${themeLabel})`}
          title={`تغییر تم (${themeLabel})`}
        >
          <ThemeIcon size={18} />
        </button>

        <button
          type="button"
          className="icon-btn"
          onClick={onOpenSettings}
          aria-label="تنظیمات پیشرفته"
          title="تنظیمات و پروفایل‌ها"
        >
          <Settings size={18} />
        </button>

        <button
          type="button"
          className="icon-btn"
          onClick={onMinimizeToTray}
          aria-label="انتقال به نوار سیستم"
          title="ارسال به System Tray"
        >
          <Minimize2 size={18} />
        </button>
      </div>
    </header>
  );
}
