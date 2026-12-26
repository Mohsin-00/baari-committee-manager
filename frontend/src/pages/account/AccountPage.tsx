import type { ReactNode } from 'react';
import { useSearchParams } from 'react-router';
import { safeNext } from '../../app/session';
import { useI18n } from '../../i18n';
import './account.css';

export function AccountPage({ title, children, below }: { title: string; children: ReactNode; below?: ReactNode }) {
  const { t } = useI18n();
  return (
    <div className="page account">
      <title>{`${title} · ${t.app.name}`}</title>
      <h1>{title}</h1>
      <div className="sheet sheet-pad account-sheet">{children}</div>
      {below && <div className="account-below">{below}</div>}
    </div>
  );
}

/** Where to go afterwards, kept while people switch between signing in and signing up. */
export function useNext() {
  const [params] = useSearchParams();
  const next = safeNext(params.get('next'));
  return { next, keep: next === '/' ? '' : `?next=${encodeURIComponent(next)}` };
}
