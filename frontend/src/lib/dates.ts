import type { Frequency } from '../api/types';

/** Dates travel as "2026-12-21". They are calendar days in Pakistan, so no time zone may shift them. */
export type Day = string;

const parts = (day: Day) => day.split('-').map(Number) as [number, number, number];
export const toUtc = (day: Day) => { const [y, m, d] = parts(day); return new Date(Date.UTC(y, m - 1, d)); };
const fromUtc = (date: Date): Day => date.toISOString().slice(0, 10);

export const addDays = (day: Day, count: number): Day => { const date = toUtc(day); date.setUTCDate(date.getUTCDate() + count); return fromUtc(date); };

/** 31 January plus a month is 28 February, not 3 March. */
export function addMonths(day: Day, count: number): Day {
  const [year, month, date] = parts(day);
  const lastOfMonth = new Date(Date.UTC(year, month - 1 + count + 1, 0)).getUTCDate();
  return fromUtc(new Date(Date.UTC(year, month - 1 + count, Math.min(date, lastOfMonth))));
}

export const daysBetween = (from: Day, to: Day) => Math.round((toUtc(to).getTime() - toUtc(from).getTime()) / 86_400_000);

/** Today in Pakistan, wherever the phone is. */
export const todayInPakistan = (): Day => new Date(Date.now() + 5 * 3_600_000).toISOString().slice(0, 10);

/** The due date of a round, counted from the first one like Schedule.cs does. */
export function dueDate(first: Day, frequency: Frequency, round: number): Day {
  if (frequency === 'monthly') return addMonths(first, round - 1);
  return addDays(first, (frequency === 'weekly' ? 7 : 14) * (round - 1));
}
