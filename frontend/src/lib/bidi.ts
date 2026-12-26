// Urdu runs from right to left, but numbers, English names and codes inside it run from left to right.
// These marks are invisible. They tell the browser what belongs together.

/** Marks nobody can see. WhatsApp puts some around phone numbers, so they come along when one is copied. */
export const unseenMarks = /[\u061C\u200B\u200E\u200F\u202A-\u202E\u2060-\u2069\uFEFF]/g;

/** For codes that always read from left to right, like a fingerprint. */
export const leftToRight = (text: string) => `\u2066${text}\u2069`;

/**
 * Numbers with gaps keep their order. Without this, "0300 1234567" in Urdu text shows as "1234567 0300".
 * Letters around them stay in the same piece, so an account number like "PK36 SCBL 0000 0011" isn't split.
 */
export const inOrder = (text: string) => text.replace(/\+?[A-Za-z0-9]+(?:[ -]\+?[A-Za-z0-9]+)+/g, (run) => (/\d[ -]\+?\d/.test(run) ? leftToRight(run) : run));

export const hasUrdu = (text: string) => /[\u0600-\u06FF]/.test(text);

/** Keeps a name, or anything else a person typed, from scrambling the sentence around it. */
export const isolate = (text: string) => `\u2068${inOrder(text)}\u2069`;
