import { X } from "lucide-react";
import type { ToastMessage } from "../types/bridge";

interface ToastContainerProps {
  toasts: ToastMessage[];
  onDismiss: (id: string) => void;
}

export function ToastContainer({ toasts, onDismiss }: ToastContainerProps) {
  if (toasts.length === 0) return null;

  return (
    <div className="toast-container" aria-live="polite" aria-atomic="true">
      {toasts.map((t) => (
        <div key={t.id} className={`toast-item toast-item--${t.kind}`} role="status">
          <div>
            <p className="toast-title">{t.title}</p>
            {t.detail && <p className="toast-detail">{t.detail}</p>}
          </div>
          <button
            type="button"
            className="toast-close"
            onClick={() => onDismiss(t.id)}
            aria-label="بستن اعلان"
          >
            <X size={16} />
          </button>
        </div>
      ))}
    </div>
  );
}
