import type { Language } from '../api/types';
import { type Day, todayInPakistan, toUtc } from './dates';

export interface Format {
  number: (value: number) => string;
  /** "Rs 10,000" */
  money: (amount: number) => string;
  /** "1.5 lakh", the way large amounts are spoken. Null when it wouldn't be exact, or below `from`, where figures read just as well. */
  spoken: (amount: number, from?: number) => string | null;
  /** "21 Dec", with the year when it isn't this one. */
  day: (day: Day) => string;
  /** "21 Dec", for dates in a row where the year is clear. */
  shortDay: (day: Day) => string;
  /** "Monday, 21 December 2026" */
  longDay: (day: Day) => string;
  /** A moment in Pakistan's time, so everyone reads the same one: "21 Dec, 4:05 pm" */
  moment: (iso: string) => string;
  time: (iso: string) => string;
  /** "Cash, 21 Dec", with this language's comma. Leaves out what is empty. */
  list: (...parts: (string | false | null | undefined)[]) => string;
  /** Puts this language's full stop after each part. */
  sentences: (...parts: string[]) => string;
  /** The calendar day a moment falls on in Pakistan. */
  dayOf: (iso: string) => Day;
}

const units = {
  en: { crore: 'crore', lakh: 'lakh', thousand: 'thousand' },
  ur: { crore: 'کروڑ', lakh: 'لاکھ', thousand: 'ہزار' },
};

const build = (language: Language): Format => {
  const locale = language === 'ur' ? 'ur-PK-u-nu-latn' : 'en-GB';
  const date = (options: Intl.DateTimeFormatOptions, timeZone = 'UTC') => new Intl.DateTimeFormat(locale, { ...options, timeZone });
  const short = date({ day: 'numeric', month: 'short' });
  const withYear = date({ day: 'numeric', month: 'short', year: 'numeric' });
  const long = date({ weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' });
  const clock = new Intl.DateTimeFormat('en-US', { hour: 'numeric', minute: '2-digit', hour12: true, timeZone: 'Asia/Karachi' });
  const number = new Intl.NumberFormat('en-US', { maximumFractionDigits: 2 });

  const day = (value: Day) => (value.slice(0, 4) === todayInPakistan().slice(0, 4) ? short : withYear).format(toUtc(value));
  const inPakistan = (iso: string) => new Date(Date.parse(iso) + 5 * 3_600_000);
  const dayOf = (iso: string) => inPakistan(iso).toISOString().slice(0, 10);
  const list: Format['list'] = (...parts) => parts.filter(Boolean).join(language === 'ur' ? '، ' : ', ');
  const stop = language === 'ur' ? '۔' : '.';
  const time = (iso: string) => {
    const [figures, half] = clock.format(new Date(iso)).split(/\s/) as [string, string];
    if (language === 'en') return `${figures}\u00a0${half.toLowerCase()}`;
    // Urdu names the part of the day instead of am and pm.
    const hour = inPakistan(iso).getUTCHours();
    const part = hour < 4 || hour >= 19 ? 'رات' : hour < 12 ? 'صبح' : hour < 16 ? 'دوپہر' : 'شام';
    return `${part} ${figures}\u00a0بجے`;
  };

  return {
    number: (value) => number.format(value),
    // The space must not break, or "Rs" ends up alone at the end of a line.
    money: (amount) => (language === 'ur' ? `${number.format(amount)}\u00a0روپے` : `Rs\u00a0${number.format(amount)}`),
    spoken: (amount, from = 100_000) => {
      if (amount < from) return null;
      const steps = [['crore', 10_000_000], ['lakh', 100_000], ['thousand', 1000]] as const;
      const step = steps.find(([, size]) => amount >= size);
      if (!step || (amount * 100) % step[1] !== 0) return null;
      return `${number.format(amount / step[1])} ${units[language][step[0]]}`;
    },
    day,
    shortDay: (value) => short.format(toUtc(value)),
    longDay: (value) => long.format(toUtc(value)),
    moment: (iso) => list(day(dayOf(iso)), time(iso)),
    time,
    list,
    sentences: (...parts) => parts.map((part) => part + stop).join(' '),
    dayOf,
  };
};

/** Names inside sentences carry invisible direction marks, which a browser tab would show as gaps. */
export const forTab = (text: string) => text.replace(/[\u2066-\u2069]/g, '');

export const formats: Record<Language, Format> = { en: build('en'), ur: build('ur') };
