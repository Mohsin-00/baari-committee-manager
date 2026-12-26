const largeEnough = 3_000_000;
const longestSide = 2200;

/**
 * Gets a proof ready to send: a big camera photo gets lighter for a slow connection, and one that says
 * where it was taken loses that. Everything else, like a screenshot, stays exactly as it is, because
 * reused ones are recognised by their exact contents.
 */
export async function prepare(file: File): Promise<File> {
  if (!file.type.startsWith('image/')) return file;
  try {
    const placed = tellsPlace(new Uint8Array(await file.slice(0, 200_000).arrayBuffer()));
    if (!placed && file.size <= largeEnough) return file;
    const picture = await createImageBitmap(file);
    const scale = Math.min(1, longestSide / Math.max(picture.width, picture.height));
    const canvas = document.createElement('canvas');
    canvas.width = Math.round(picture.width * scale);
    canvas.height = Math.round(picture.height * scale);
    canvas.getContext('2d')!.drawImage(picture, 0, 0, canvas.width, canvas.height);
    picture.close();
    const redrawn = await new Promise<Blob | null>((resolve) => { canvas.toBlob(resolve, 'image/jpeg', 0.85); });
    return redrawn && (placed || redrawn.size < file.size) ? new File([redrawn], 'photo.jpg', { type: 'image/jpeg' }) : file;
  } catch {
    return file; // This browser can't open it. The server decides whether to take it.
  }
}

/**
 * Whether a photo says where it was taken. Cameras write that into the start of the file as Exif: a
 * list of 12-byte entries in the byte order it names first ("II" or "MM"), where 0x8825 is the location.
 */
export function tellsPlace(start: Uint8Array): boolean {
  const text = Array.from(start, (byte) => String.fromCharCode(byte)).join('');
  if (text.includes('GPSLatitude')) return true; // Written out in words by some photo editors.
  const exif = text.indexOf('Exif\0\0');
  if (exif < 0) return false;
  try {
    const view = new DataView(start.buffer, start.byteOffset + exif + 6, start.byteLength - exif - 6);
    const little = view.getUint16(0) === 0x4949;
    const list = view.getUint32(4, little);
    const count = view.getUint16(list, little);
    for (let entry = 0; entry < count; entry++) if (view.getUint16(list + 2 + entry * 12, little) === 0x8825) return true;
    return false;
  } catch {
    return true; // It can't be read to the end, so take no chances.
  }
}
