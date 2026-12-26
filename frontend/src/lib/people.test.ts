import { describe, expect, it } from 'vitest';
import { readPeople } from './people';
import { normalizePhone, showPhone, whatsApp } from './phone';

describe('phone numbers', () => {
  it.each(['0300 1234567', '0300-1234567', '۰۳۰۰ ۱۲۳۴۵۶۷', '٠٣٠٠١٢٣٤٥٦٧', '3001234567', '+92 300 1234567', '00923001234567', '923001234567'])('reads %s', (written) => {
    expect(normalizePhone(written)).toBe('+923001234567');
  });

  it('refuses numbers that cannot be right', () => {
    for (const wrong of ['', '12345', '0300 123456', '042 35761999', '+92 42 35761999']) expect(normalizePhone(wrong)).toBeNull();
  });

  it('keeps numbers from abroad', () => {
    expect(normalizePhone('+44 7700 900123')).toBe('+447700900123');
    expect(showPhone('+447700900123')).toBe('+447700900123');
    expect(showPhone('+923001234567')).toBe('0300 1234567');
  });

  it('reads a number copied from WhatsApp, with the unseen marks around it', () => {
    expect(normalizePhone('\u202A+44 7700 900123\u202C')).toBe('+447700900123');
    expect(readPeople('Bilal \u202A+92 300 1234567\u202C\nHira')).toEqual([{ name: 'Bilal', phone: '0300 1234567', shares: 1 }, { name: 'Hira', phone: '', shares: 1 }]);
  });

  it('builds a WhatsApp link', () => {
    expect(whatsApp('Rs 10,000 & thanks', '+923001234567')).toBe('https://wa.me/923001234567?text=Rs%2010%2C000%20%26%20thanks');
    expect(whatsApp('hi')).toBe('https://wa.me/?text=hi');
  });
});

describe('a pasted list of people', () => {
  it('reads names, numbers and shares the way people write them', () => {
    expect(readPeople('1. Bilal Ahmed 0300 1234567\n2) Usman Tariq x2\n- Nani Jan\n\nنسرین باجی - 0321-7654321 (2)')).toEqual([
      { name: 'Bilal Ahmed', phone: '0300 1234567', shares: 1 },
      { name: 'Usman Tariq', phone: '', shares: 2 },
      { name: 'Nani Jan', phone: '', shares: 1 },
      { name: 'نسرین باجی', phone: '0321 7654321', shares: 2 },
    ]);
  });

  it('understands a list copied from WhatsApp', () => {
    expect(readPeople('*Cousins BC* 🎉\n1. Bilal bhai ✅\n2) Nasreen Khala\n3- Tariq (2 shares) +92 321 5551234\n4 Sadia Baji 2 hissay\n5. نانی جان ۲ حصے\nSend by the 5th please')).toEqual([
      { name: 'Bilal bhai', phone: '', shares: 1 },
      { name: 'Nasreen Khala', phone: '', shares: 1 },
      { name: 'Tariq', phone: '0321 5551234', shares: 2 },
      { name: 'Sadia Baji', phone: '', shares: 2 },
      { name: 'نانی جان', phone: '', shares: 2 },
    ]);
  });

  it('only leaves out what is clearly not a person', () => {
    expect(readPeople('1. Bilal\nNani Jan\n2. Usman\nHira 0300 5555555')).toHaveLength(4);
    expect(readPeople('Members:\nBilal\nUsman')).toHaveLength(2);
  });

  it("doesn't mistake a name for shares", () => {
    expect(readPeople('Maxwell 5\nAlex')).toEqual([
      { name: 'Maxwell 5', phone: '', shares: 1 },
      { name: 'Alex', phone: '', shares: 1 },
    ]);
  });
});
