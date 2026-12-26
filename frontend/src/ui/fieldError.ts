import { createContext, useContext, useState } from 'react';

/** Why the form around an input was refused the last time it was sent. */
export const LastFailure = createContext<unknown>(null);

/** An error is about the value that was sent, so it goes away as soon as that value changes. */
export function useFieldError(error: string | null | undefined, value: unknown) {
  const failure = useContext(LastFailure);
  const [sent, setSent] = useState({ failure, value });
  if (sent.failure !== failure) setSent({ failure, value });
  return sent.value === value ? error : null;
}
