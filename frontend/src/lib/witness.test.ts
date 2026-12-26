import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { RecordRow } from './ledger';
import { compareSighting, contradicted, noteSighting, type Sighting, sightings } from './witness';

const record = (...hashes: string[]): RecordRow[] => hashes.map((hash, index) => ({ sequence: index + 1, body: '{}', previousHash: '', hash }));
const seenAt = (line: number, hash: string, at = '2026-10-01T10:00:00Z'): Sighting => ({ line, hash, at });
const later = Date.parse('2026-10-02T10:00:00Z');

describe('what this device has seen of a record', () => {
  beforeEach(() => {
    const kept = new Map<string, string>();
    vi.stubGlobal('localStorage', { getItem: (key: string) => kept.get(key) ?? null, setItem: (key: string, value: string) => kept.set(key, value) });
  });
  afterEach(() => { vi.unstubAllGlobals(); });

  it('notes each new line once, per committee', () => {
    noteSighting('one', 4, 'd');
    noteSighting('one', 4, 'd');
    noteSighting('one', 6, 'f');
    noteSighting('two', 1, 'z');
    expect(sightings('one').map(({ line, hash }) => [line, hash])).toEqual([[4, 'd'], [6, 'f']]);
    expect(sightings('two')).toHaveLength(1);
  });

  it('keeps both fingerprints when the same line changes, as that is the evidence', () => {
    noteSighting('one', 4, 'd');
    noteSighting('one', 4, 'other');
    expect(contradicted(record('a', 'b', 'c', 'other'), sightings('one'), Date.now() + 1)).toMatchObject([{ line: 4, hash: 'd' }]);
  });

  it('looks up the last line it saw on every visit, and notes the newest one while that is still there', async () => {
    const visit = (rows: RecordRow[]) => {
      const lineAt = vi.fn((line: number) => Promise.resolve(rows.findLast((row) => row.sequence <= line)));
      return { lineAt, result: compareSighting('one', { line: rows.length, hash: rows.at(-1)!.hash }, lineAt) };
    };
    expect(await visit(record('a', 'b')).result).toBeNull();
    const nothingNew = visit(record('a', 'b'));
    expect(await nothingNew.result).toBeNull();
    expect(nothingNew.lineAt).not.toHaveBeenCalled();
    expect(await visit(record('a', 'b', 'c', 'd')).result).toBeNull();

    // Rewritten, or cut off at the end: it says so on every visit, and never takes the false line for a true one.
    const rewritten = record('a', 'B', 'C', 'D', 'E');
    expect(await visit(rewritten).result).toMatchObject({ line: 4, hash: 'd' });
    expect(await visit(rewritten).result).toMatchObject({ line: 4, hash: 'd' });
    expect(await visit(record('a', 'b', 'c')).result).toMatchObject({ line: 4, hash: 'd' });
    expect(await visit(record('a', 'b', 'c', 'd', 'e')).result).toBeNull();
    expect(sightings('one').map(({ hash }) => hash)).toEqual(['b', 'd', 'e']);
  });

  it('survives storage that is full, refused or damaged', () => {
    vi.stubGlobal('localStorage', { getItem: () => '{"not": "a list"}', setItem: () => { throw new Error('full'); } });
    expect(sightings('one')).toEqual([]);
    expect(() => noteSighting('one', 1, 'a')).not.toThrow();
  });
});

describe('comparing it with the record', () => {
  it('is content while the record only grows', () => {
    expect(contradicted(record('a', 'b', 'c', 'd'), [seenAt(1, 'a'), seenAt(3, 'c')], later)).toEqual([]);
  });

  it('notices a rewritten past, even when the newest lines look fine', () => {
    expect(contradicted(record('a', 'B', 'C', 'D'), [seenAt(1, 'a'), seenAt(3, 'c')], later)).toMatchObject([{ line: 3 }]);
  });

  it('notices lines that were cut off the end', () => {
    expect(contradicted(record('a', 'b'), [seenAt(2, 'b'), seenAt(4, 'd')], later)).toMatchObject([{ line: 4 }]);
  });

  it('is not alarmed by a copy that was loaded before the newest line was noted', () => {
    expect(contradicted(record('a', 'b'), [seenAt(3, 'c', '2026-10-03T10:00:00Z')], later)).toEqual([]);
  });
});
