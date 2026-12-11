const SIZE = 192; // pixels; the largest place it is shown is 82 px wide

/**
 * Reads a picture and returns it as a small square JPEG data URL. The photo is loaded with every
 * dashboard, so it must stay small (about 10 KB), whatever the user chooses.
 */
export async function readPhoto(file: File): Promise<string> {
  const image = await createImageBitmap(file);
  try {
    const side = Math.min(image.width, image.height);
    const canvas = document.createElement('canvas');
    canvas.width = SIZE;
    canvas.height = SIZE;
    const context = canvas.getContext('2d')!;
    context.fillStyle = '#fff'; // JPEG has no transparency
    context.fillRect(0, 0, SIZE, SIZE);
    context.drawImage(
      image,
      (image.width - side) / 2,
      (image.height - side) / 2,
      side,
      side,
      0,
      0,
      SIZE,
      SIZE
    );
    return canvas.toDataURL('image/jpeg', 0.85);
  } finally {
    image.close();
  }
}
