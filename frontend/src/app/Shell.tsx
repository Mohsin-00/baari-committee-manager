import { useQuery } from '@tanstack/react-query';
import { Bell, UserRound, WifiOff } from 'lucide-react';
import { Suspense, useCallback, useEffect, useRef, useState } from 'react';
import { Link, Outlet, ScrollRestoration, useLocation } from 'react-router';
import { LiveProvider } from '../api/live';
import { queries } from '../api/queries';
import type { Notification } from '../api/types';
import { useI18n } from '../i18n';
import { describeNews } from '../lib/describe';
import { ButtonLink } from '../ui/Button';
import { Loading, useToast } from '../ui/Notices';
import { Ring } from './Brand';
import { useForgetOnSignOut, useSession } from './session';
import './shell.css';

export function Shell() {
  const { t, f } = useI18n();
  const session = useSession();
  const toast = useToast();
  const { pathname } = useLocation();
  useForgetOnSignOut();
  useFocusOnNewPage(pathname);

  const announce = useCallback((news: Notification) => toast(describeNews(news, t, f), 'news'), [toast, t, f]);

  return (
    <LiveProvider userId={session?.user.id ?? null} onNews={announce}>
      <a className="skip-link" href="#main">{t.app.skip}</a>
      <header className="topbar no-print">
        <div className="topbar-inner">
          <Link to="/" className="brand"><Ring />{t.app.name}</Link>
          <nav className="topbar-end">{session ? <SignedInLinks /> : <SignedOutLinks />}</nav>
        </div>
        <OfflineBar />
      </header>
      <main id="main" tabIndex={-1}>
        <Suspense fallback={<div className="page"><Loading /></div>}><Outlet /></Suspense>
      </main>
      <ScrollRestoration getKey={(location) => (/^\/(committees|s)\//.test(location.pathname) ? location.pathname : location.key)} />
    </LiveProvider>
  );
}

function SignedInLinks() {
  const { t } = useI18n();
  const news = useQuery(queries.notifications());
  const unread = news.data?.filter((item) => !item.read).length ?? 0;
  return (
    <>
      <Link to="/notifications" className="icon-button" aria-label={unread > 0 ? t.app.unread(unread) : t.app.news} title={t.app.news}>
        <Bell aria-hidden="true" />
        {unread > 0 && <span className="badge" aria-hidden="true">{unread > 9 ? '9+' : unread}</span>}
      </Link>
      <Link to="/settings" className="icon-button" aria-label={t.app.settings} title={t.app.settings}><UserRound aria-hidden="true" /></Link>
    </>
  );
}

function SignedOutLinks() {
  const { t } = useI18n();
  const { pathname } = useLocation();
  return (
    <>
      <LanguageButton />
      {pathname !== '/sign-in' && <ButtonLink small to="/sign-in">{t.account.signIn}</ButtonLink>}
    </>
  );
}

export function LanguageButton() {
  const { t, language, setLanguage } = useI18n();
  const other = language === 'ur' ? 'en' : 'ur';
  return <button type="button" className="button button-quiet button-small" lang={other} onClick={() => setLanguage(other)}>{t.app.otherLanguage}</button>;
}

function OfflineBar() {
  const { t } = useI18n();
  const [online, setOnline] = useState(navigator.onLine);
  useEffect(() => {
    const update = () => setOnline(navigator.onLine);
    window.addEventListener('online', update);
    window.addEventListener('offline', update);
    return () => { window.removeEventListener('online', update); window.removeEventListener('offline', update); };
  }, []);
  return online ? null : <p className="offline" role="status"><WifiOff aria-hidden="true" />{t.app.offline}</p>;
}

/** Tells screen readers and keyboards that a new page opened. Tabs of one committee count as the same page. */
function useFocusOnNewPage(pathname: string) {
  const place = pathname.split('/').slice(0, 3).join('/');
  const previous = useRef(place);
  useEffect(() => {
    if (previous.current !== place) document.getElementById('main')?.focus({ preventScroll: true });
    previous.current = place;
  }, [place]);
}
