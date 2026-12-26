import { describe, expect, it } from 'vitest';
import { formats } from './format';

const { en, ur } = formats;
const plain = (text: string) => text.replace(/[\u00a0\u202f]/g, ' ');

describe('how things are written', () => {
  it('writes rupees', () => {
    expect(plain(en.money(100000))).toBe('Rs 100,000');
    expect(plain(ur.money(100000))).toBe('100,000 روپے');
  });

  it.each([[500, null], [2500, '2.5 thousand'], [10000, '10 thousand'], [100000, '1 lakh'], [150000, '1.5 lakh'], [1250000, '12.5 lakh'], [10000000, '1 crore'], [123456, null]])('says %i as %s', (amount, spoken) => {
    expect(en.spoken(amount, 1000)).toBe(spoken);
  });

  it('says large amounts in Urdu', () => {
    expect(ur.spoken(150000)).toBe('1.5 لاکھ');
  });

  it('adds the year only when it is a different one', () => {
    const year = new Date().getFullYear();
    expect(en.day(`${year}-06-05`)).toBe('5 Jun');
    expect(en.day('2031-02-21')).toBe('21 Feb 2031');
    expect(ur.day('2031-02-21')).toContain('فروری');
  });

  it("uses Pakistan's clock, also around midnight", () => {
    expect(en.dayOf('2031-02-20T20:30:00Z')).toBe('2031-02-21');
    expect(plain(en.moment('2031-02-20T20:30:00Z'))).toBe('21 Feb 2031, 1:30 am');
  });

  it.each([['20:30', 'رات 1:30 بجے'], ['00:05', 'صبح 5:05 بجے'], ['07:00', 'دوپہر 12:00 بجے'], ['13:34', 'شام 6:34 بجے'], ['15:00', 'رات 8:00 بجے']])('says %s UTC the way Urdu does', (utc, spoken) => {
    expect(plain(ur.time(`2031-02-20T${utc}:00Z`))).toBe(spoken);
  });

  it('joins facts with the comma of the language', () => {
    expect(en.list('Cash', null, '21 Dec')).toBe('Cash, 21 Dec');
    expect(ur.list('نقد', '', '21 دسمبر')).toBe('نقد، 21 دسمبر');
    expect(en.sentences('Monthly', '6 shares')).toBe('Monthly. 6 shares.');
    expect(ur.sentences('ہر مہینے', '6 حصے')).toBe('ہر مہینے۔ 6 حصے۔');
  });
});
