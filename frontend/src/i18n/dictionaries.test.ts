import { readdirSync, readFileSync } from 'node:fs';
import path from 'node:path';
import { describe, expect, it } from 'vitest';
import { describeEntry, describeNews } from '../lib/describe';
import { formats } from '../lib/format';
import { en } from './en';
import { ur } from './ur';

// The API answers with codes, and this app has the sentences. These tests read the C# source,
// so a code added there can't ship without its sentence in both languages.
const backend = path.resolve(import.meta.dirname, '../../../backend/src');
const source = readdirSync(backend, { recursive: true, encoding: 'utf8' })
  .filter((file) => file.endsWith('.cs') && !/[\\/](obj|bin|Migrations|Demo)[\\/]/.test(file))
  .map((file) => readFileSync(path.join(backend, file), 'utf8'))
  .join('\n');

const find = (pattern: RegExp) => new Set([...source.matchAll(pattern)].map((match) => match[1]!));
/** Every dotted code inside the calls to a method, including both sides of "a ? x : y". */
const codesIn = (method: string) => new Set(
  [...source.matchAll(new RegExp(`change\\.${method}\\(([\\s\\S]*?)(?:, new|, Line|, line|, \\(|\\);)`, 'g'))].flatMap((call) => [...call[1]!.matchAll(/"([a-z]+\.[a-z_]+)"/g)].map((match) => match[1]!)),
);

const languages = [['English', en], ['Urdu', ur]] as const;

describe.each(languages)('%s', (_, t) => {
  it('has a sentence for every error', () => {
    const codes = new Set([
      ...find(/new\("([a-z_.]+)", (?:\$)?"/g),
      ...find(/ErrorMessage = "([a-z_]+)"/g),
      ...find(/\["code"\] = "([a-z_.]+)"/g),
      'conflict', 'bad_request', 'unexpected', 'file.too_large', 'account.signed_out', 'account.wrong_sign_in',
    ]);
    expect(codes.size).toBeGreaterThan(50);
    expect([...codes].filter((code) => !(code in t.errors))).toEqual([]);
  });

  it('has a sentence for every kind of record line', () => {
    const types = codesIn('Record');
    expect(types.size).toBeGreaterThan(30);
    expect([...types].filter((type) => !(type in t.record.entries))).toEqual([]);
  });

  it('has a sentence for every notification', () => {
    const kinds = new Set(['Tell', 'TellOrganizer', 'TellEveryone'].flatMap((method) => [...codesIn(method)]));
    expect(kinds.size).toBeGreaterThan(20);
    expect([...kinds].filter((kind) => !(kind in t.news.kinds))).toEqual([]);
  });
});

describe('the sentences', () => {
  const entry = (type: string, data: Record<string, unknown>) => ({ committee: 'c', seq: 1, at: '2026-12-25T09:00:00Z', by: 'Ayesha', type, data });
  const clean = (text: string) => text.replace(/[\u2068\u2069]/g, '').replace(/\u00a0/g, ' ');

  it('fills in the details', () => {
    const year = new Date().getFullYear();
    const paid = entry('payment.recorded', { member: 'Nani Jan', round: 5, amount: 10000, method: 'cash', paidOn: `${year}-06-19` });
    expect(clean(describeEntry(paid, en, formats.en))).toBe('Wrote down Nani Jan’s Rs 10,000 for round 5 (Cash), paid 19 Jun');
    expect(clean(describeEntry(entry('draw.completed', { order: [{ seat: 's1', name: 'Hira' }, { seat: 's2', name: 'Bilal' }] }), en, formats.en))).toBe('The draw came out: 1. Hira, 2. Bilal');
    expect(clean(describeNews({ kind: 'payment.late', data: { days: '1', round: '5', amount: '10000', dueDate: `${year}-06-21`, committee: 'Khan' } }, en, formats.en))).toBe('Your Rs 10,000 is 1 day late');
  });

  it('tells one from many', () => {
    const turns = (list: string) => ({ kind: 'committee.started', data: { turns: list, date: '2031-06-21' } });
    expect(clean(describeNews(turns('4'), en, formats.en))).toBe('The committee has started. Your turn is round 4, on 21 Jun 2031');
    expect(clean(describeNews(turns('4, 9'), en, formats.en))).toBe('The committee has started. Your turns are rounds 4, 9, the first on 21 Jun 2031');
    expect(clean(describeNews(turns('4, 9'), ur, formats.ur))).toContain('آپ کی باریاں: 4، 9، پہلی');
    expect(clean(describeEntry(entry('member.added', { member: 'Hira', shares: 1 }), ur, formats.ur))).toBe('Hira کو 1 حصے کے ساتھ شامل کیا');
    expect(clean(describeEntry(entry('member.added', { member: 'Hira', shares: 2 }), ur, formats.ur))).toBe('Hira کو 2 حصوں کے ساتھ شامل کیا');
    expect(ur.todo.chase_late(1).text).toBe('1 ادائیگی لیٹ ہے');
    expect(ur.todo.chase_late(3).text).toBe('3 ادائیگیاں لیٹ ہیں');
  });

  it('never prints a hole', () => {
    // Every sentence, filled with sample data, in both languages.
    const data = { member: 'Bilal', was: 'Bilal A.', name: 'Khan', amount: 10000, pot: 100000, frequency: 'monthly', people: 9, rounds: 10, round: 5, shares: 2, method: 'cash', paidOn: '2026-12-19', reason: 'x', problem: 'x', entrants: [{ name: 'a' }], order: [{ name: 'a' }, 'b'], from: 'A', to: 'B', fromTurn: 3, toTurn: 6 };
    const news = { member: 'Bilal', amount: '10000', round: '5', days: '2', dueDate: '2026-12-21', date: '2026-12-21', reason: 'x', problem: 'x', turns: '4, 9', names: 'A, B', theirTurn: '3', yourTurn: '6', from: 'A', to: 'B', turn: '6' };
    for (const [language, t] of [['en', en], ['ur', ur]] as const) {
      for (const type of Object.keys(t.record.entries)) expect(describeEntry(entry(type, data), t, formats[language])).not.toMatch(/undefined|NaN|null|\[object/);
      for (const kind of Object.keys(t.news.kinds)) expect(describeNews({ kind, data: news }, t, formats[language])).not.toMatch(/undefined|NaN|null|\[object/);
    }
  });
});
