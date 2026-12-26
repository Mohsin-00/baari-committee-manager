import { hashHex } from './draw';

/** One line of the record, exactly as the server stores it. */
export interface RecordRow {
  sequence: number;
  /** The stored text. Its fingerprint covers these exact characters, so it is never re-formatted before checking. */
  body: string;
  previousHash: string;
  hash: string;
}

export interface RecordEntry {
  committee: string;
  seq: number;
  at: string;
  type: string;
  by: string;
  data: Record<string, unknown>;
}

const beforeFirst = '0'.repeat(64);

export type RecordCheck = { ok: true; entries: number; fingerprint: string } | { ok: false; brokenAt: number };

/**
 * Works out every fingerprint again, oldest line first. Each one covers the line and the fingerprint
 * before it, so changing, adding or removing an old line breaks everything after it.
 */
export function checkRecord(rows: readonly RecordRow[]): RecordCheck {
  let previous = beforeFirst;
  for (const [index, row] of rows.entries()) {
    const expected = index + 1;
    const intact =
      row.sequence === expected &&
      row.previousHash === previous &&
      hashHex(`${previous}\n${row.body}`) === row.hash &&
      (JSON.parse(row.body) as RecordEntry).seq === expected;
    if (!intact) return { ok: false, brokenAt: expected };
    previous = row.hash;
  }
  return { ok: true, entries: rows.length, fingerprint: previous };
}

export const readEntry = (row: RecordRow) => JSON.parse(row.body) as RecordEntry;

/** "a3f9 22c1 …": short enough to read out, long enough that it can't be matched on purpose. */
export const shortFingerprint = (hash: string) => hash.slice(0, 16).match(/.{4}/g)!.join(' ');

/** Finds the line a saved fingerprint belongs to. People may paste the short form, with spaces, or a whole message. */
export function findFingerprint(rows: readonly RecordRow[], text: string): RecordRow | null {
  const groups = text.toLowerCase().match(/\b[0-9a-f]{4}(?: [0-9a-f]{4}){3}\b|\b[0-9a-f]{16,64}\b/g) ?? [];
  for (const group of groups) {
    const wanted = group.replaceAll(' ', '');
    const row = rows.find((candidate) => candidate.hash.startsWith(wanted));
    if (row) return row;
  }
  return null;
}
