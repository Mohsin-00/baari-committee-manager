import { describe, expect, it } from 'vitest';
import { hashHex } from './draw';
import { checkRecord, findFingerprint, type RecordRow, shortFingerprint } from './ledger';

function record(...lines: { type: string; data: object }[]): RecordRow[] {
  let previousHash = '0'.repeat(64);
  return lines.map((line, index) => {
    const body = JSON.stringify({ v: 1, committee: 'c1', seq: index + 1, at: `2026-12-0${index + 1}T09:00:00Z`, by: 'عائشہ', ...line });
    const row = { sequence: index + 1, body, previousHash, hash: hashHex(`${previousHash}\n${body}`) };
    previousHash = row.hash;
    return row;
  });
}

const rows = record(
  { type: 'committee.created', data: { amount: 10000 } },
  { type: 'payment.recorded', data: { member: 'Bilal', round: 1 } },
  { type: 'payment.recorded', data: { member: 'Usman', round: 1 } },
);
const fixed = (at: number, change: Partial<RecordRow>) => rows.map((row, index) => (index === at ? { ...row, ...change } : row));

describe('checking the record', () => {
  it('accepts an untouched record', () => {
    expect(checkRecord(rows)).toEqual({ ok: true, entries: 3, fingerprint: rows[2]!.hash });
  });

  it('finds a changed line', () => {
    expect(checkRecord(fixed(1, { body: rows[1]!.body.replace('Bilal', 'Hamza') }))).toEqual({ ok: false, brokenAt: 2 });
  });

  it('finds a changed line even when its own fingerprint was updated to match', () => {
    const body = rows[1]!.body.replace('Bilal', 'Hamza');
    expect(checkRecord(fixed(1, { body, hash: hashHex(`${rows[1]!.previousHash}\n${body}`) }))).toEqual({ ok: false, brokenAt: 3 });
  });

  it('finds a removed line and a swapped pair', () => {
    expect(checkRecord(rows.filter((_, index) => index !== 1))).toEqual({ ok: false, brokenAt: 2 });
    expect(checkRecord([rows[0]!, rows[2]!, rows[1]!])).toEqual({ ok: false, brokenAt: 2 });
  });

  it('finds a saved fingerprint in whatever was pasted', () => {
    const { hash } = rows[1]!;
    expect(findFingerprint(rows, `Khan committee, line 2: ${shortFingerprint(hash)}`)).toBe(rows[1]);
    expect(findFingerprint(rows, hash.toUpperCase())).toBe(rows[1]);
    expect(findFingerprint(rows, 'dead beef dead beef')).toBeNull();
    expect(findFingerprint(rows, 'hello')).toBeNull();
  });
});
