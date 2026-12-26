import { describe, expect, it } from 'vitest';
import { tellsPlace } from './image';

/** The start of a JPEG whose camera notes hold these entries. */
function photo(tags: number[], little: boolean, count = tags.length) {
  const bytes = new Uint8Array(12 + 10 + tags.length * 12);
  bytes.set([0xff, 0xd8, 0xff, 0xe1, 0, 0]);
  bytes.set(new TextEncoder().encode('Exif\0\0'), 6);
  const view = new DataView(bytes.buffer, 12);
  view.setUint16(0, little ? 0x4949 : 0x4d4d);
  view.setUint16(2, 42, little);
  view.setUint32(4, 8, little);
  view.setUint16(8, count, little);
  tags.forEach((tag, i) => view.setUint16(10 + i * 12, tag, little));
  return bytes;
}

const [make, orientation, place] = [0x010f, 0x0112, 0x8825];

describe('tellsPlace', () => {
  it('finds the location in either byte order', () => {
    expect(tellsPlace(photo([make, orientation, place], true))).toBe(true);
    expect(tellsPlace(photo([make, orientation, place], false))).toBe(true);
  });

  it('leaves other camera notes and screenshots alone', () => {
    expect(tellsPlace(photo([make, orientation], true))).toBe(false);
    expect(tellsPlace(new Uint8Array([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a]))).toBe(false);
    expect(tellsPlace(new Uint8Array())).toBe(false);
  });

  it('counts notes it can’t read to the end as a yes', () => {
    expect(tellsPlace(photo([make], true, 40))).toBe(true);
  });

  it('finds it written out in words', () => {
    expect(tellsPlace(new TextEncoder().encode('<x exif:GPSLatitude="24,51.6N"/>'))).toBe(true);
  });

  it('works on a part of a longer buffer', () => {
    const whole = new Uint8Array([1, 2, 3, ...photo([place], true)]);
    expect(tellsPlace(whole.subarray(3))).toBe(true);
  });
});
