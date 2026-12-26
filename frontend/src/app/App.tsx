import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { useCallback, useEffect, useState } from 'react';
import { RouterProvider } from 'react-router/dom';
import { ApiError, refreshSession, sessionStore, wasSignedIn } from '../api/client';
import { useI18n } from '../i18n';
import { LanguageProvider } from '../i18n/LanguageProvider';
import { LoadError, ToastProvider } from '../ui/Notices';
import { languageWasChosen } from './preferences';
import { router } from './routes';

const client = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 20_000,
      // Only a lost connection is worth another try. A refusal stays a refusal.
      retry: (count, error) => count < 2 && error instanceof ApiError && (error.status === 0 || error.status >= 500),
    },
  },
});

export function App() {
  return (
    <QueryClientProvider client={client}>
      <LanguageProvider>
        <ToastProvider>
          <Start />
        </ToastProvider>
      </LanguageProvider>
    </QueryClientProvider>
  );
}

/** Picks the session up again before showing anything, so signed-in people never see the sign-in page flash by. */
function Start() {
  const { setLanguage } = useI18n();
  const [state, setState] = useState<'starting' | 'ready' | 'offline'>(wasSignedIn() ? 'starting' : 'ready');

  const start = useCallback(() => {
    refreshSession().then(() => setState('ready'), () => setState('offline'));
  }, []);
  useEffect(() => { if (state === 'starting') start(); }, [state, start]);

  // On a new device the account's language wins, until somebody picks one here.
  useEffect(() => sessionStore.subscribe(() => {
    const user = sessionStore.current()?.user;
    if (user && !languageWasChosen()) setLanguage(user.language);
  }), [setLanguage]);

  if (state === 'starting') return null;
  if (state === 'offline') return <main className="page page-narrow"><LoadError error={new ApiError(0, 'offline')} retry={() => setState('starting')} /></main>;
  return <RouterProvider router={router} />;
}
