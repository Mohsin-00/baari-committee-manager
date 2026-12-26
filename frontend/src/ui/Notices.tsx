import { Bell, CircleAlert, CircleCheck, RotateCw } from 'lucide-react';
import { createContext, type ReactNode, useCallback, useContext, useEffect, useRef, useState } from 'react';
import { useI18n } from '../i18n';
import { Button } from './Button';

type Kind = 'ok' | 'error' | 'news';
type Toast = (text: string, kind?: Kind) => void;
const icons = { ok: CircleCheck, error: CircleAlert, news: Bell };
const ToastContext = createContext<Toast>(() => {});
export const useToast = () => useContext(ToastContext);

export function ToastProvider({ children }: { children: ReactNode }) {
  const [toasts, setToasts] = useState<{ id: number; text: string; kind: Kind }[]>([]);
  const last = useRef(0);
  const show = useCallback<Toast>((text, kind = 'ok') => {
    const id = ++last.current;
    setToasts((shown) => [...shown.filter((toast) => toast.text !== text).slice(-1), { id, text, kind }]);
    // Longer texts stay longer.
    setTimeout(() => setToasts((shown) => shown.filter((toast) => toast.id !== id)), 3500 + text.length * 45);
  }, []);

  // Shown again for every new notice, which puts it above a dialog that opened in the meantime.
  const region = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const element = region.current;
    if (element?.matches('[popover]:popover-open')) element.hidePopover();
    if (toasts.length > 0) element?.showPopover?.();
  }, [toasts]);

  return (
    <ToastContext value={show}>
      {children}
      <div className="only-heard" role="status">{toasts.at(-1)?.text}</div>
      <div ref={region} popover="manual" className="toasts" aria-hidden="true">
        {toasts.map(({ id, text, kind }) => { const Icon = icons[kind]; return <div key={id} className="toast"><Icon />{text}</div>; })}
      </div>
    </ToastContext>
  );
}

export function Loading() {
  const { t } = useI18n();
  return (
    <div className="loading" role="status">
      <span className="only-heard">{t.app.loading}</span>
      <div className="loading-line" /><div className="loading-line" /><div className="loading-line" />
    </div>
  );
}

export function LoadError({ error, retry }: { error: unknown; retry: () => void }) {
  const { t, explain } = useI18n();
  return (
    <div className="sheet empty" role="alert">
      <p>{explain(error)}</p>
      <Button icon={RotateCw} onClick={retry}>{t.common.retry}</Button>
    </div>
  );
}
