import { useQueryClient } from '@tanstack/react-query';
import { useEffect, useSyncExternalStore } from 'react';
import { Navigate, Outlet, useLocation } from 'react-router';
import { sessionStore } from '../api/client';

export const useSession = () => useSyncExternalStore(sessionStore.subscribe, sessionStore.current);

/** For pages that need an account. Afterwards people land where they were going. */
export function SignedIn() {
  const session = useSession();
  const { pathname, search } = useLocation();
  if (!session) return <Navigate to={`/sign-in?next=${encodeURIComponent(pathname + search)}`} replace />;
  return <Outlet />;
}

/** Only ever a path inside this app, so a crafted link can't send somebody elsewhere after signing in. */
export function safeNext(next: string | null): string {
  return next && /^\/(?![/\\])/.test(next) ? next : '/';
}

/** Nothing one person loaded may stay around for the next one on the same phone. */
export function useForgetOnSignOut() {
  const client = useQueryClient();
  const userId = useSession()?.user.id;
  useEffect(() => () => { if (userId) client.clear(); }, [client, userId]);
}
