import { describe, expect, it } from 'vitest';
import { addMonths, daysBetween, dueDate } from './dates';

describe('due dates', () => {
  it('counts months from the first date, so the 31st comes back', () => {
    expect([1, 2, 3, 4].map((round) => dueDate('2027-01-31', 'monthly', round))).toEqual(['2027-01-31', '2027-02-28', '2027-03-31', '2027-04-30']);
  });

  it('knows leap years and the end of the year', () => {
    expect(addMonths('2028-01-31', 1)).toBe('2028-02-29');
    expect(addMonths('2026-12-21', 1)).toBe('2027-01-21');
  });

  it('counts weeks', () => {
    expect(dueDate('2026-12-27', 'weekly', 2)).toBe('2027-01-03');
    expect(dueDate('2026-12-27', 'fortnightly', 3)).toBe('2027-01-24');
  });

  it('counts whole days', () => {
    expect(daysBetween('2026-12-21', '2026-12-25')).toBe(4);
    expect(daysBetween('2026-12-25', '2026-12-21')).toBe(-4);
  });
});
