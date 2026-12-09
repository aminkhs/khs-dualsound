import { AlertTriangle, Bluetooth, Download, RefreshCw, RotateCcw } from "lucide-react";
import type { EngineSnapshot } from "../types/bridge";

interface SmartBannerProps {
  snapshot: EngineSnapshot;
  onRestoreDefault: () => void;
  onRefreshDevices: () => void;
  onOpenExternalUrl: (url: string) => void;
  onSwitchToMirror: () => void;
}

export function SmartBanner({
  snapshot,
  onRestoreDefault,
  onRefreshDevices,
  onOpenExternalUrl,
  onSwitchToMirror
}: SmartBannerProps) {
  // Priority 1: Pending crash recovery
  if (snapshot.pendingRecovery) {
    return (
      <section className="smart-banner" role="alert">
        <div className="smart-banner-content">
          <AlertTriangle size={22} />
          <div>
            <h3 className="smart-banner-title">بازیابی خروجی پیش‌فرض ویندوز</h3>
            <p className="smart-banner-desc">
              در اجرای قبلی خروجی پیش‌فرض روی دستگاه مجازی باقی مانده بود. می‌توانید همین الان آن را به «
              {snapshot.pendingRecovery.previousDefaultDeviceName}» برگردانید.
            </p>
          </div>
        </div>
        <div className="smart-banner-actions">
          <button type="button" className="khs-button khs-button--dark" onClick={onRestoreDefault}>
            <RotateCcw size={16} />
            بازگردانی صدای ویندوز
          </button>
        </div>
      </section>
    );
  }

  // Priority 2: VirtualHub selected without virtual driver
  if (snapshot.mode === "VirtualHub" && !snapshot.virtualDriverAvailable) {
    return (
      <section className="smart-banner" role="status">
        <div className="smart-banner-content">
          <Download size={22} />
          <div>
            <h3 className="smart-banner-title">درایور صوتی مجازی نصب نیست</h3>
            <p className="smart-banner-desc">
              برای استفاده از حالت «هاب مجازی» (کنترل مستقل ولوم و تأخیر هر دو خروجی)، درایور رایگان و امضاشده
              VB-Cable را نصب کنید یا همین الان بدون نیاز به نصب از حالت «آینه‌ای» استفاده کنید.
            </p>
          </div>
        </div>
        <div className="smart-banner-actions">
          <button
            type="button"
            className="khs-button khs-button--dark"
            onClick={() => onOpenExternalUrl("https://vb-audio.com/Cable/")}
          >
            <Download size={16} />
            دانلود رایگان VB-Cable
          </button>
          <button type="button" className="khs-button khs-button--outline" onClick={onRefreshDevices}>
            <RefreshCw size={16} />
            بررسی مجدد
          </button>
          <button type="button" className="khs-button khs-button--outline" onClick={onSwitchToMirror}>
            استفاده از حالت آینه‌ای
          </button>
        </div>
      </section>
    );
  }

  // Priority 3: Both selected outputs are Bluetooth
  const devA = snapshot.devices.find((d) => d.id === snapshot.outputA.deviceId);
  const devB = snapshot.devices.find((d) => d.id === snapshot.outputB.deviceId);
  if (devA?.isBluetooth && devB?.isBluetooth) {
    return (
      <section className="smart-banner" role="note">
        <div className="smart-banner-content">
          <Bluetooth size={22} />
          <div>
            <h3 className="smart-banner-title">نکته پخش همزمان روی دو دستگاه بلوتوث ۵+</h3>
            <p className="smart-banner-desc">
              اگر هر دو هدفون در لیست خروجی‌های ویندوز فعال باشند برنامه همزمان صدا می‌فرستد. در صورت افت کیفیت یا
              قطع‌ووصلی روی کارت بلوتوث داخلی، استفاده از LE Audio یا یک دانگل بلوتوث USB دوم پایداری کامل می‌دهد.
            </p>
          </div>
        </div>
      </section>
    );
  }

  return null;
}
