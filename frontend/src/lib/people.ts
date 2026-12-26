import { unseenMarks } from './bidi';
import { latinDigits, normalizePhone, showPhone } from './phone';

export interface PersonLine { name: string; phone: string; shares: number }

const listMark = /^(?:\d{1,2}(?:\s*[.)\-:]|\s+(?=\p{L}))|[-•*])\s*/u;
const sharesWritten = /(?:\bx\s?|×\s?)(\d{1,2})\b|\(\s*(\d{1,2})\s*\)|\(?\s*\b(\d{1,2})\s*(?:shares?|committees?|kametis?|hiss\w+|حص\p{L}+|کمیٹی\p{L}*)\s*\)?/iu;

/**
 * Reads a pasted list, one person a line, the way it comes out of a notebook or WhatsApp group:
 * "1. Bilal Ahmed 0300 1234567", "Usman x2", "- Nani Jan (2 shares)".
 */
export function readPeople(text: string): PersonLine[] {
  const lines = text.split(/\r?\n/)
    // Ticks and other emoji, WhatsApp's bold stars, and marks nobody can see.
    .map((line) => latinDigits(line).replace(unseenMarks, ' ').replace(/[\p{Extended_Pictographic}\uFE0F]/gu, ' ').replace(/\*(\S[^*]*)\*/g, '$1').trim())
    .filter(Boolean);
  const first = lines.findIndex((line) => listMark.test(line));
  const last = lines.findLastIndex((line) => listMark.test(line));

  return lines.flatMap((line, index) => {
    let rest = line.replace(listMark, '');

    let phone = '';
    const number = /(?:\+|00)?\d[\d\s-]{8,}\d/.exec(rest);
    const normalized = number && normalizePhone(number[0]);
    if (normalized) {
      phone = showPhone(normalized);
      rest = `${rest.slice(0, number.index)} ${rest.slice(number.index + number[0].length)}`;
    }
    // "Cousins BC list" above a numbered list is its title, not a person, and so is a note below it.
    if (!phone && ((last > first && (index < first || index > last)) || line.endsWith(':'))) return [];

    let shares = 1;
    const many = sharesWritten.exec(rest);
    if (many) {
      shares = Math.min(10, Math.max(1, Number(many[1] ?? many[2] ?? many[3])));
      rest = `${rest.slice(0, many.index)} ${rest.slice(many.index + many[0].length)}`;
    }

    const name = rest.replace(/^[\s,;:|–-]+|[\s,;:|–-]+$/gu, '').replace(/\s+/g, ' ').slice(0, 80).trim();
    return name ? [{ name, phone, shares }] : [];
  });
}
