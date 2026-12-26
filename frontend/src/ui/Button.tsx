import type { LucideIcon } from 'lucide-react';
import type { ComponentProps, ReactNode } from 'react';
import { Link, type LinkProps } from 'react-router';

interface Look { look?: 'primary' | 'plain' | 'quiet' | 'danger'; small?: boolean; wide?: boolean; icon?: LucideIcon }

const classes = ({ look = 'plain', small, wide }: Look, extra?: string) =>
  ['button', look !== 'plain' && `button-${look}`, small && 'button-small', wide && 'button-wide', extra].filter(Boolean).join(' ');

/** `busy` keeps the button in place and focusable while its request runs. */
export function Button({ look, small, wide, icon: Icon, busy, className, children, onClick, type = 'button', ...rest }: ComponentProps<'button'> & Look & { busy?: boolean }) {
  return (
    <button
      type={type}
      className={classes({ look, small, wide }, className)}
      aria-disabled={busy || undefined}
      onClick={(event) => { if (busy) event.preventDefault(); else onClick?.(event); }}
      {...rest}
    >
      {busy ? <span className="spinner" aria-hidden="true" /> : Icon && <Icon aria-hidden="true" />}
      {children}
    </button>
  );
}

export function ButtonLink({ look, small, wide, icon: Icon, className, children, ...rest }: LinkProps & Look) {
  return <Link className={classes({ look, small, wide }, className)} {...rest}>{Icon && <Icon aria-hidden="true" />}{children}</Link>;
}

/** Leaves the app, for example to WhatsApp. */
export function ButtonAway({ look, small, wide, icon: Icon, children, href }: Look & { href: string; children: ReactNode }) {
  return <a className={classes({ look, small, wide })} href={href} target="_blank" rel="noreferrer">{Icon && <Icon aria-hidden="true" />}{children}</a>;
}

export function IconButton({ icon: Icon, label, className, ...rest }: ComponentProps<'button'> & { icon: LucideIcon; label: string }) {
  return <button type="button" className={['icon-button', className].filter(Boolean).join(' ')} aria-label={label} title={label} {...rest}><Icon aria-hidden="true" /></button>;
}
