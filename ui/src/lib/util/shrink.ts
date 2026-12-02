/**
 * Screenshot zum Verschicken verkleinern: höchstens 1920 Pixel breit, als JPEG. Ist das Ergebnis noch zu groß,
 * wird die Qualität und dann die Größe schrittweise gesenkt. Liefert reines Base64 (ohne "data:"-Präfix).
 */
export async function shrinkImage(url: string, maxChars = 700_000): Promise<string> {
  const image = new Image();
  image.decoding = 'async';
  image.src = url;
  await image.decode();
  let width = Math.min(1920, image.naturalWidth);
  for (let attempt = 0; attempt < 8; attempt++) {
    const height = Math.round((image.naturalHeight * width) / image.naturalWidth);
    const canvas = document.createElement('canvas');
    canvas.width = width;
    canvas.height = height;
    const context = canvas.getContext('2d');
    if (!context) throw new Error('canvas');
    context.drawImage(image, 0, 0, width, height);
    for (const quality of [0.88, 0.8, 0.7]) {
      const data = canvas.toDataURL('image/jpeg', quality);
      const base64 = data.slice(data.indexOf(',') + 1);
      if (base64.length <= maxChars) return base64;
    }
    width = Math.round(width * 0.8);
  }
  throw new Error('too large');
}
