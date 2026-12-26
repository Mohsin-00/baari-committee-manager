import type { RecordRow } from './ledger';

/**
 * Every visit to a committee notes the newest line of its record and that line's fingerprint. Whoever
 * controls the database could rewrite the whole record with fresh fingerprints, but the ones noted here
 * would be gone from it, and the device says so.
 */
export interface Sighting { line: number; hash: string; at: string }

const keep = 500;
const keyOf = (committeeId: string) => `baari.record.${committeeId}`;

export function sightings(committeeId: string): Sighting[] {
  try {
    const kept: unknown = JSON.parse(localStorage.getItem(keyOf(committeeId)) ?? '[]');
    return Array.isArray(kept) ? (kept as Sighting[]) : [];
  } catch {
    return []; // No storage in this browser, or something else wrote there.
  }
}

export function noteSighting(committeeId: string, line: number, hash: string) {
  const seen = sightings(committeeId);
  if (seen.some((other) => other.hash === hash)) return;
  try {
    localStorage.setItem(keyOf(committeeId), JSON.stringify([...seen, { line, hash, at: new Date().toISOString() }].slice(-keep)));
  } catch {
    // Private windows may refuse. The other checks still work.
  }
}

/**
 * Looks up the line this device saw last. If the record still has it, the newest line is noted. If not, the
 * old one is returned and stays the last one noted, so every later visit finds it missing too.
 */
export async function compareSighting(committeeId: string, newest: { line: number; hash: string }, lineAt: (line: number) => Promise<RecordRow | undefined>): Promise<Sighting | null> {
  const last = sightings(committeeId).at(-1);
  if (last?.hash === newest.hash) return null;
  if (last && (await lineAt(last.line))?.hash !== last.hash) return last;
  noteSighting(committeeId, newest.line, newest.hash);
  return null;
}

/**
 * The sightings this record doesn't continue, oldest first. `loadedAt` is when the lines arrived: a line
 * noted after that isn't missing, it just isn't in this copy yet.
 */
export const contradicted = (rows: readonly RecordRow[], seen: readonly Sighting[], loadedAt: number) =>
  seen.filter(({ line, hash, at }) => (line <= rows.length ? rows[line - 1]!.hash !== hash : Date.parse(at) < loadedAt));
