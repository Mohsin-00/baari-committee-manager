import { type ReactNode, useLayoutEffect, useRef, useState } from 'react';
import { LastFailure } from './fieldError';

/** Sends on Enter, shows what went wrong, and moves to the first input that needs fixing. */
export function Form({ onSubmit, message, failed, children }: { onSubmit: () => void; message: string | null; failed: unknown; children: ReactNode }) {
  const form = useRef<HTMLFormElement>(null);
  const [onlyOne, setOnlyOne] = useState(false);
  useLayoutEffect(() => {
    if (!failed) return;
    // One marked input says it all. A summary on top helps from the second one.
    setOnlyOne(form.current!.querySelectorAll('.field-error').length === 1);
    const wrong = form.current!.querySelector<HTMLElement>('[aria-invalid="true"], [data-invalid]') ?? form.current!.querySelector<HTMLElement>('.form-error');
    wrong?.closest('details')?.setAttribute('open', '');
    wrong?.focus();
  }, [failed]);
  return (
    <form ref={form} className="form" noValidate onSubmit={(event) => { event.preventDefault(); onSubmit(); }}>
      {message && !onlyOne && <p className="form-error" role="alert" tabIndex={-1}>{message}</p>}
      <LastFailure value={failed}>{children}</LastFailure>
    </form>
  );
}
