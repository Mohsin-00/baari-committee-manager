/**
 * What this device saw and sent while a draw was open. At the end it can compare for itself,
 * instead of trusting what the server says it was.
 */
export interface DrawMemory {
  seal: string;
  /** Usually one value. After a lost connection there may be a newer one that nobody confirmed. */
  sent: string[];
}

const keyOf = (drawId: string) => `baari.draw.${drawId}`;

export function recallDraw(drawId: string): DrawMemory | null {
  try {
    return JSON.parse(localStorage.getItem(keyOf(drawId)) ?? 'null') as DrawMemory | null;
  } catch {
    return null;
  }
}

function keep(drawId: string, memory: DrawMemory) {
  try {
    localStorage.setItem(keyOf(drawId), JSON.stringify(memory));
  } catch {
    // Without storage this device can still check the seal and the order.
  }
}

/** The first seal wins: a later one that differs is exactly what has to be noticed. */
export function sawSeal(drawId: string, seal: string) {
  if (!recallDraw(drawId)) keep(drawId, { seal, sent: [] });
}

export function sendingMark(drawId: string, value: string) {
  const memory = recallDraw(drawId);
  if (memory) keep(drawId, { ...memory, sent: [...memory.sent, value] });
}

export function markArrived(drawId: string, value: string) {
  const memory = recallDraw(drawId);
  if (memory) keep(drawId, { ...memory, sent: [value] });
}
