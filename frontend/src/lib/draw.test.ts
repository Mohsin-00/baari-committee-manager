import { describe, expect, it } from 'vitest';
import vectors from '../../../shared/draw-vectors.json';
import { checkDraw, mixOf, newMark, orderOf, sealOf } from './draw';

describe('the draw, worked out again in the browser', () => {
  it.each(vectors.map((vector) => [vector.entrants.length, vector] as const))('matches the server for %i slips', (_, vector) => {
    expect(sealOf(vector.secret)).toBe(vector.seal);
    expect(mixOf(vector)).toBe(vector.mix);
    expect(orderOf(vector)).toEqual(vector.order);
  });

  const vector = vectors.find((candidate) => candidate.marks.length > 1)!;
  const mine = vector.marks[0]!;
  const finished = { ...vector, seals: [vector.seal, vector.seal], revealed: vector.order, myMark: mine };

  it('passes an honest draw', () => {
    expect(checkDraw(finished)).toEqual({ sealMatches: true, orderMatches: true, myMarkUsed: true });
  });

  it('notices a secret swapped after the draw opened', () => {
    expect(checkDraw({ ...finished, secret: '0'.repeat(64) })).toMatchObject({ sealMatches: false, orderMatches: false });
  });

  it('notices two names changing places', () => {
    const [first, second, ...rest] = vector.order;
    expect(checkDraw({ ...finished, revealed: [second!, first!, ...rest] }).orderMatches).toBe(false);
  });

  it("notices when a member's own value was left out or replaced", () => {
    const without = { ...finished, marks: vector.marks.filter((mark) => mark !== mine) };
    expect(checkDraw(without)).toMatchObject({ orderMatches: false, myMarkUsed: false });
    expect(checkDraw({ ...finished, myMark: { ...mine, value: 'f'.repeat(32) } }).myMarkUsed).toBe(false);
    expect(checkDraw({ ...finished, myMark: null }).myMarkUsed).toBeNull();
  });

  it('notices a seal that was swapped together with its secret', () => {
    // The server shows a new pair that fits, but this device or the record still has the first seal.
    expect(checkDraw({ ...finished, seals: [vector.seal, 'e'.repeat(64)] }).sealMatches).toBe(false);
    expect(checkDraw({ ...finished, seals: [] }).sealMatches).toBe(false);
  });

  it('checks a single pick against the start of the order', () => {
    expect(checkDraw({ ...finished, revealed: vector.order.slice(0, 1) }).orderMatches).toBe(true);
    expect(checkDraw({ ...finished, revealed: [] }).orderMatches).toBe(false);
  });

  it('makes marks the server accepts', () => {
    expect(newMark()).toMatch(/^[0-9a-f]{32}$/);
    expect(newMark()).not.toBe(newMark());
  });
});
