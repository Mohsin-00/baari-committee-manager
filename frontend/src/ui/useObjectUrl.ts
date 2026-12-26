import { useEffect, useState } from 'react';

/** An address for showing a file that is only in memory. It is given back when the file changes or the page closes. */
export function useObjectUrl(file: Blob | null | undefined): string | null {
  const [address, setAddress] = useState<string | null>(null);
  useEffect(() => {
    if (!file) return;
    const created = URL.createObjectURL(file);
    // Creating the address needs a matching clean-up, so it has to happen here and not while rendering.
    // oxlint-disable-next-line react/set-state-in-effect
    setAddress(created);
    return () => { URL.revokeObjectURL(created); setAddress(null); };
  }, [file]);
  return address;
}
