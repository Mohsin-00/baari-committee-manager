import { Check, Copy, MessageCircle } from 'lucide-react';
import { useEffect, useState } from 'react';
import { whatsApp } from '../lib/phone';
import { useI18n } from '../i18n';
import { Button, ButtonAway } from './Button';
import { useToast } from './Notices';

/** Copies text, also on plain http, where the browser's clipboard isn't available. */
export async function copyText(text: string) {
  if (navigator.clipboard) return navigator.clipboard.writeText(text);
  const box = document.createElement('textarea');
  box.value = text;
  box.style.position = 'fixed';
  box.style.opacity = '0';
  // Inside an open dialog the rest of the page can't be focused.
  (document.querySelector('dialog[open]') ?? document.body).append(box);
  box.select();
  const copied = document.execCommand('copy');
  box.remove();
  if (!copied) throw new Error('copy');
}

/** A copy button that says so itself once it worked. */
export function CopyButton({ text, label, small = true }: { text: string; label?: string; small?: boolean }) {
  const { t } = useI18n();
  const toast = useToast();
  const [copied, setCopied] = useState(false);
  useEffect(() => {
    if (!copied) return;
    const timer = setTimeout(() => setCopied(false), 2500);
    return () => clearTimeout(timer);
  }, [copied]);
  return (
    <Button small={small} icon={copied ? Check : Copy} aria-live="polite" onClick={() => void copyText(text).then(() => setCopied(true), () => toast(t.errors.unexpected, 'error'))}>
      {copied ? t.common.copied : (label ?? t.common.copy)}
    </Button>
  );
}

/** A link with the two ways people pass it on. */
export function ShareLink({ link, message, phone }: { link: string; message: string; phone?: string | null }) {
  const { t } = useI18n();
  return (
    <div className="link-box">
      <span className="link-text">{link}</span>
      <div className="row">
        <ButtonAway small look="primary" icon={MessageCircle} href={whatsApp(message, phone)}>{t.common.whatsApp}</ButtonAway>
        <CopyButton text={link} />
      </div>
    </div>
  );
}
