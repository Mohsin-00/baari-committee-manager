import { sha256 } from '@noble/hashes/sha2.js';
import { bytesToHex, utf8ToBytes } from '@noble/hashes/utils.js';

/**
 * The draw, worked out a second time on this device. It has to stay in step with DrawAlgorithm.cs;
 * both are tested against shared/draw-vectors.json.
 *
 * The browser's own crypto.subtle isn't used because it is missing on plain http, which is how
 * people open the app over their home network.
 */
export interface DrawInput {
  drawId: string;
  secret: string;
  /** Seat ids, in the order they went into the bowl. */
  entrants: readonly string[];
  marks: readonly { memberId: string; value: string }[];
}

const hash = (text: string) => sha256(utf8ToBytes(text));
export const hashHex = (text: string) => bytesToHex(hash(text));

/** What was published before anyone took part. Opening it later shows the secret never changed. */
export const sealOf = (secret: string) => hashHex(secret);

/** Mixes the organizer's sealed secret with what every member added. */
export function mixOf({ drawId, secret, entrants, marks }: DrawInput): string {
  const added = marks.map((mark) => `${mark.memberId}:${mark.value}`).sort();
  return hashHex(`baari-draw-v1|${drawId}|${secret}|${entrants.join(',')}|${added.join(',')}`);
}

/** An endless run of 32-bit numbers from the mix. */
function* numbers(mix: string): Generator<number, never> {
  for (let block = 0; ; block++) {
    const bytes = hash(`${mix}:${block}`);
    const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    for (let at = 0; at < bytes.byteLength; at += 4) yield view.getUint32(at);
  }
}

/** The order the slips come out in. */
export function orderOf(input: DrawInput): string[] {
  const stream = numbers(mixOf(input));
  const below = (limit: number) => {
    // Numbers past the last full multiple are thrown away. Keeping them would favour the first names.
    const usable = Math.floor(2 ** 32 / limit) * limit;
    for (;;) {
      const next = stream.next().value;
      if (next < usable) return next % limit;
    }
  };

  const order = [...input.entrants];
  for (let last = order.length - 1; last > 0; last--) {
    const pick = below(last + 1);
    [order[last], order[pick]] = [order[pick]!, order[last]!];
  }
  return order;
}

/** The random value one person adds. */
export function newMark(): string {
  return bytesToHex(crypto.getRandomValues(new Uint8Array(16)));
}

export interface DrawCheck {
  /** The secret is the one sealed before the draw opened. */
  sealMatches: boolean;
  /** Doing the draw again gives the same names in the same order. */
  orderMatches: boolean;
  /** The value this person added is in the result. Null when they added none from this device. */
  myMarkUsed: boolean | null;
}

/**
 * `seals` is every copy of the seal this device could get hold of: the one it saw while the draw was
 * still open, and the one on the record. They all have to fit the secret.
 */
export function checkDraw(input: DrawInput & { seals: readonly string[]; revealed: readonly string[]; myMark: { memberId: string; value: string } | null }): DrawCheck {
  const order = orderOf(input);
  return {
    sealMatches: input.seals.length > 0 && input.seals.every((seal) => seal === sealOf(input.secret)),
    orderMatches: input.revealed.length > 0 && input.revealed.every((seat, index) => order[index] === seat),
    myMarkUsed: input.myMark && input.marks.some((mark) => mark.memberId === input.myMark!.memberId && mark.value === input.myMark!.value),
  };
}
