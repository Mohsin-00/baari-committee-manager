import { describe, expect, it } from 'vitest';
import { inOrder, isolate } from './bidi';

const seen = (text: string) => text.replace(/\u2066/g, '<').replace(/\u2069/g, '>').replace(/\u2068/g, '[');

describe('figures inside Urdu text', () => {
  it.each([
    ['پیسے ایزی پیسہ 0300 1234567 پر بھیجیں', 'پیسے ایزی پیسہ <0300 1234567> پر بھیجیں'],
    ['0300-1234567 یا +92 321 5551234', '<0300-1234567> یا <+92 321 5551234>'],
    ['5 تاریخ کو 10,000 روپے', '5 تاریخ کو 10,000 روپے'],
    ['PK36 SCBL 0000 0011 2345 میں ڈالیں', '<PK36 SCBL 0000 0011 2345> میں ڈالیں'],
    ['دفتر BC 2026 کے لیے', 'دفتر BC 2026 کے لیے'],
  ])('keeps the order of %s', (typed, shown) => {
    expect(seen(inOrder(typed))).toBe(shown);
  });

  it('also does it for a name or a reason in the middle of a sentence', () => {
    expect(seen(isolate('نمبر 0300 1234567 غلط ہے'))).toBe('[نمبر <0300 1234567> غلط ہے>');
  });
});
