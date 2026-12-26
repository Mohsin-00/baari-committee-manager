import type { Dictionary } from '../i18n/en';
import { type Day, daysBetween } from './dates';

/** "today", "in 3 days", "4 days ago" */
export function when(day: Day, today: Day, t: Dictionary): string {
  const days = daysBetween(today, day);
  if (days === 0) return t.when.today;
  if (days === 1) return t.when.tomorrow;
  if (days === -1) return t.when.yesterday;
  return days > 0 ? t.when.inDays(days) : t.when.daysAgo(-days);
}
