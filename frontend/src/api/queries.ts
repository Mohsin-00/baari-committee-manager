import { queryOptions } from '@tanstack/react-query';
import type { RecordRow } from '../lib/ledger';
import { api } from './client';
import type { Committee, Dashboard, Draw, JoinPreview, Notification, Submission } from './types';

/** Where a committee is read from: as somebody in it, or through its read-only link. */
export type Source = `/committees/${string}` | `/shared/${string}`;

export const queries = {
  about: () => queryOptions({ queryKey: ['about'], queryFn: () => api.get<{ demo: boolean }>('/about'), staleTime: Infinity }),
  dashboard: () => queryOptions({ queryKey: ['dashboard'], queryFn: () => api.get<Dashboard>('/dashboard') }),
  notifications: () => queryOptions({ queryKey: ['notifications'], queryFn: () => api.get<Notification[]>('/notifications') }),
  committee: (source: Source) => queryOptions({ queryKey: ['committee', source], queryFn: () => api.get<Committee>(source) }),
  history: (committeeId: string, installmentId: string) => queryOptions({
    queryKey: ['history', installmentId],
    queryFn: () => api.get<Submission[]>(`/committees/${committeeId}/installments/${installmentId}/history`),
  }),
  proof: (committeeId: string, submissionId: string) => queryOptions({
    queryKey: ['proof', submissionId],
    queryFn: () => api.file(`/committees/${committeeId}/proofs/${submissionId}/file`),
    staleTime: Infinity,
    gcTime: 60_000,
  }),
  draw: (committeeId: string, drawId: string) => queryOptions({ queryKey: ['draw', drawId], queryFn: () => api.get<Draw>(`/committees/${committeeId}/draws/${drawId}`) }),
  join: (code: string) => queryOptions({ queryKey: ['join', code], queryFn: () => api.get<JoinPreview>(`/join/${encodeURIComponent(code)}`), retry: false }),
  /** The whole record, oldest line first. Checking it needs every line. */
  record: (source: Source) => queryOptions({
    queryKey: ['record', source],
    queryFn: async () => {
      const rows: RecordRow[] = [];
      for (;;) {
        const before = rows.length > 0 ? `&before=${rows.at(-1)!.sequence}` : '';
        const page = await api.get<RecordRow[]>(`${source}/ledger?take=500${before}`);
        rows.push(...page);
        if (page.length < 500) return rows.reverse();
      }
    },
  }),
};
