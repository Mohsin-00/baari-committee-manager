import { useLayoutEffect } from 'react';
import { hasUrdu } from '../lib/bidi';

/**
 * Urdu letters reach far above and below their line. People in one committee read it in different
 * languages, so a page in English also gets that room as soon as it shows an Urdu name.
 */
export function UrduNames({ among }: { among: (string | null | undefined)[] }) {
  const present = among.some((name) => name && hasUrdu(name));
  useLayoutEffect(() => {
    document.documentElement.classList.toggle('urdu-names', present);
    return () => document.documentElement.classList.remove('urdu-names');
  }, [present]);
  return null;
}
