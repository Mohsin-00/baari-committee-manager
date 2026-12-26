import { X } from 'lucide-react';
import { type ReactNode, useId, useLayoutEffect, useRef } from 'react';
import { useI18n } from '../i18n';
import { IconButton } from './Button';

/** The browser's own modal dialog: it traps focus, closes with Escape and gives focus back afterwards. */
export function Dialog({ title, onClose, wide, children }: { title: ReactNode; onClose: () => void; wide?: boolean; children: ReactNode }) {
  const { t } = useI18n();
  const dialog = useRef<HTMLDialogElement>(null);
  const heading = useId();

  // A layout effect is undone while the dialog is still in the page. Later the browser can't give the focus back.
  useLayoutEffect(() => {
    const element = dialog.current!;
    if (!element.open) element.showModal();
    // Without this the focus lands on the close button.
    element.querySelector<HTMLElement>('[data-first]')?.focus();
    // The page behind shouldn't scroll along.
    document.body.style.overflow = 'hidden';
    return () => {
      document.body.style.overflow = '';
      element.close();
      // What opened it may be gone by now, like the button of a payment that was just approved.
      const focused = document.activeElement;
      if (!focused || focused === document.body || element.contains(focused)) document.getElementById('main')?.focus({ preventScroll: true });
    };
  }, []);

  return (
    // Clicking beside the dialog is a shortcut. The keyboard has Escape, which arrives as onCancel.
    // oxlint-disable-next-line jsx-a11y/click-events-have-key-events, jsx-a11y/no-noninteractive-element-interactions
    <dialog
      ref={dialog}
      className={wide ? 'dialog dialog-wide' : 'dialog'}
      aria-labelledby={heading}
      onCancel={(event) => { event.preventDefault(); onClose(); }}
      onClick={(event) => {
        // A click on the dimmed page lands on the dialog element itself, outside its box.
        if (event.target !== event.currentTarget) return;
        const box = event.currentTarget.getBoundingClientRect();
        const inside = event.clientX >= box.left && event.clientX <= box.right && event.clientY >= box.top && event.clientY <= box.bottom;
        if (!inside) onClose();
      }}
    >
      <div className="dialog-head">
        <h2 id={heading}>{title}</h2>
        <IconButton icon={X} label={t.common.close} onClick={onClose} />
      </div>
      <div className="dialog-body">{children}</div>
    </dialog>
  );
}
