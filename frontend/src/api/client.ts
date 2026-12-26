import type { Session, User } from './types';

/** A refusal from the API. `code` is stable and has a sentence in both languages. */
export class ApiError extends Error {
  readonly status: number;
  readonly code: string;
  /** Codes for single inputs, keyed like "phone" or "members[2].name". */
  readonly fields: Readonly<Record<string, string>>;

  constructor(status: number, code: string, fields: Record<string, string> = {}) {
    super(code);
    this.status = status;
    this.code = code;
    this.fields = fields;
  }
}

// ── Session ──────────────────────────────────────────────────────────
// The access token only ever lives in memory. A second token sits in a cookie that scripts can't
// read, and is swapped for a new pair when the first one runs out.

const signedInFlag = 'baari.signedIn';
const listeners = new Set<() => void>();
let session: Session | null = null;
let tokenGoodUntil = 0;
let refreshing: Promise<boolean> | null = null;

export const sessionStore = {
  current: () => session,
  subscribe(listener: () => void) {
    listeners.add(listener);
    return () => { listeners.delete(listener); };
  },
};

export const wasSignedIn = () => localStorage.getItem(signedInFlag) !== null;

export function setSession(next: Session | null) {
  session = next;
  if (next) {
    localStorage.setItem(signedInFlag, '1');
    // How long the token lasts, by the server's clock. Comparing dates would fail on a phone set to the wrong time.
    const { iat, exp } = JSON.parse(atob(next.accessToken.split('.')[1]!.replaceAll('-', '+').replaceAll('_', '/'))) as { iat: number; exp: number };
    tokenGoodUntil = performance.now() + (exp - iat - 30) * 1000;
  } else {
    localStorage.removeItem(signedInFlag);
  }
  listeners.forEach((listener) => listener());
}

export function updateUser(user: User) {
  if (session) {
    session = { ...session, user };
    listeners.forEach((listener) => listener());
  }
}

// Signing out in one tab signs out the others.
window.addEventListener('storage', (event) => {
  if (event.key === signedInFlag && event.newValue === null && session) setSession(null);
});

/** Gets a new token. Calls made at the same time share one request, because each refresh token works once. */
export function refreshSession(): Promise<boolean> {
  refreshing ??= (async () => {
    const response = await fetch('/api/auth/refresh', { method: 'POST' });
    if (response.ok) setSession((await response.json()) as Session);
    else if (response.status === 401) setSession(null);
    return response.ok;
  })().finally(() => { refreshing = null; });
  return refreshing;
}

export async function currentToken(): Promise<string> {
  if (session && performance.now() > tokenGoodUntil) await refreshSession().catch(() => false);
  return session?.accessToken ?? '';
}

// ── Requests ─────────────────────────────────────────────────────────

async function send(method: string, path: string, body?: unknown): Promise<Response> {
  const headers = new Headers();
  const token = await currentToken();
  if (token) headers.set('authorization', `Bearer ${token}`);
  const isForm = body instanceof FormData;
  if (body !== undefined && !isForm) headers.set('content-type', 'application/json');
  try {
    return await fetch(`/api${path}`, { method, headers, body: body === undefined ? undefined : isForm ? body : JSON.stringify(body) });
  } catch {
    throw new ApiError(0, 'offline');
  }
}

async function readError(response: Response): Promise<ApiError> {
  const problem = (await response.json().catch(() => null)) as { code?: string; errors?: Record<string, string[]> } | null;
  // "Members[0].Name" → "members[0].name"
  const fields = Object.fromEntries(
    Object.entries(problem?.errors ?? {}).map(([key, codes]) => [key.replace(/(^|\.)([A-Z])/g, (_, dot: string, letter: string) => dot + letter.toLowerCase()), codes[0] ?? 'invalid']),
  );
  const fallback = Object.keys(fields).length > 0 ? 'invalid'
    : response.status === 401 ? 'account.signed_out'
    : response.status === 404 ? 'not_found'
    : response.status === 413 ? 'file.too_large'
    : response.status === 429 ? 'too_many'
    : response.status === 502 || response.status === 503 || response.status === 504 ? 'offline'
    : 'unexpected';
  return new ApiError(response.status, problem?.code ?? fallback, fields);
}

async function call(method: string, path: string, body?: unknown): Promise<Response> {
  let response = await send(method, path, body);
  if (response.status === 401 && session) {
    const renewed = await refreshSession().catch(() => null);
    if (renewed === null) throw new ApiError(0, 'offline');
    if (renewed) response = await send(method, path, body);
  }
  if (!response.ok) throw await readError(response);
  return response;
}

async function json<T>(method: string, path: string, body?: unknown): Promise<T> {
  const response = await call(method, path, body);
  const text = await response.text();
  return (text ? JSON.parse(text) : undefined) as T;
}

export const api = {
  get: <T>(path: string) => json<T>('GET', path),
  post: <T = void>(path: string, body?: unknown) => json<T>('POST', path, body),
  put: <T = void>(path: string, body?: unknown) => json<T>('PUT', path, body),
  delete: <T = void>(path: string) => json<T>('DELETE', path),
  file: async (path: string) => (await call('GET', path)).blob(),
};

export async function signOut() {
  await fetch('/api/auth/sign-out', { method: 'POST' }).catch(() => null);
  localStorage.removeItem(signedInFlag); // The other tabs hear this and sign out too.
  location.replace('/'); // A fresh page has nothing of this person left in memory.
}
