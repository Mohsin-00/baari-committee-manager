import { inOrder } from '../lib/bidi';

/** Something a person wrote. Every line reads in its own direction, whatever language the page is in. */
export function Typed({ text, className }: { text: string; className?: string }) {
  return <p className={['typed', className].filter(Boolean).join(' ')}>{inOrder(text)}</p>;
}

/** A transaction number and the like. Always from left to right. */
export function Code({ children }: { children: string }) {
  return <bdi dir="ltr">{children}</bdi>;
}
