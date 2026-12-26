import { createContext, useContext } from 'react';
import type { Source } from '../../api/queries';
import type { Committee } from '../../api/types';
import type { Book } from '../../lib/book';

export interface OpenCommittee {
  c: Committee;
  book: Book;
  source: Source;
  /** The address its pages start with. */
  base: string;
  /** Opened through the read-only link, by somebody who may not be in it. */
  shared: boolean;
}

export const CommitteeContext = createContext<OpenCommittee | null>(null);

export function useCommittee(): OpenCommittee {
  const open = useContext(CommitteeContext);
  if (!open) throw new Error('useCommittee needs a committee page around it');
  return open;
}
