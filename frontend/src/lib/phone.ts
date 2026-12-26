import { unseenMarks } from './bidi';

/** An Urdu keyboard writes ۰۳۰۰. It means the same as 0300. */
export const latinDigits = (text: string) => text.replace(/[۰-۹٠-٩]/g, (digit) => String(digit.charCodeAt(0) & 0xf));

/** Mirrors PhoneNumber.cs, so a typo shows up while typing and not after sending. Returns "+923001234567" or null. */
export function normalizePhone(input: string): string | null {
  const text = latinDigits(input).replace(unseenMarks, '').trim();
  const digits = text.replace(/\D/g, '');
  const candidate = text.startsWith('+') ? `+${digits}`
    : digits.startsWith('00') ? `+${digits.slice(2)}`
    : /^03\d{9}$/.test(digits) ? `+92${digits.slice(1)}`
    : /^3\d{9}$/.test(digits) ? `+92${digits}`
    : /^923\d{9}$/.test(digits) ? `+${digits}`
    : '';
  if (candidate.startsWith('+92') && !/^\+923\d{9}$/.test(candidate)) return null;
  return /^\+[1-9]\d{7,14}$/.test(candidate) ? candidate : null;
}

/** "0300 1234567", the way people here write it. Numbers from other countries stay as they are. */
export function showPhone(phone: string): string {
  const local = /^\+92(3\d{2})(\d{7})$/.exec(phone);
  return local ? `0${local[1]} ${local[2]}` : phone;
}

/** Opens a WhatsApp chat with the text ready to send. Without a number, WhatsApp asks who to send it to. */
export const whatsApp = (text: string, phone?: string | null) => `https://wa.me/${phone?.replace('+', '') ?? ''}?text=${encodeURIComponent(text)}`;
