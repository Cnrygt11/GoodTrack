const UNREADABLE_IMAGE =
  'Görsel açılamadı. Lütfen JPEG, PNG, GIF veya WebP biçiminde bir dosya seçin.';

const FULL = { maxSide: 800, quality: 0.7 };
/** Liste ve kartlardaki küçük görsel (~10 KB); tam görseli taşımamak için ayrı saklanır. */
const THUMBNAIL = { maxSide: 160, quality: 0.6 };

const readAsDataUrl = (file: File) =>
  new Promise<string>((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result));
    reader.onerror = () => reject(new Error(UNREADABLE_IMAGE));
    reader.readAsDataURL(file);
  });

/** Güvenlik kuralları (CSP) blob adreslerine izin vermediğinden dosya data adresiyle açılır. */
async function openImage(file: File): Promise<HTMLImageElement> {
  const source = await readAsDataUrl(file);
  return new Promise((resolve, reject) => {
    const image = new Image();
    image.onload = () => resolve(image);
    image.onerror = () => reject(new Error(UNREADABLE_IMAGE));
    image.src = source;
  });
}

function toJpeg(image: HTMLImageElement, { maxSide, quality }: typeof FULL): string {
  const scale = Math.min(1, maxSide / Math.max(image.width, image.height));
  const canvas = document.createElement('canvas');
  canvas.width = Math.max(1, Math.round(image.width * scale));
  canvas.height = Math.max(1, Math.round(image.height * scale));
  const context = canvas.getContext('2d');
  if (!context) throw new Error(UNREADABLE_IMAGE);
  // JPEG saydamlık taşımaz; zemin boyanmazsa saydam yerler siyah çıkar.
  context.fillStyle = '#fff';
  context.fillRect(0, 0, canvas.width, canvas.height);
  context.drawImage(image, 0, 0, canvas.width, canvas.height);
  return canvas.toDataURL('image/jpeg', quality);
}

/** Görseli en fazla 800 piksele küçültüp JPEG data adresi olarak döner. */
export async function compressImage(file: File): Promise<string> {
  return toJpeg(await openImage(file), FULL);
}

/** Görseli tam ve küçük boyda hazırlar; dosya bir kez açılır. */
export async function compressWithThumbnail(
  file: File,
): Promise<{ image: string; thumbnail: string }> {
  const image = await openImage(file);
  return { image: toJpeg(image, FULL), thumbnail: toJpeg(image, THUMBNAIL) };
}

/** Seçilen dosyaları alır ve seçiciyi boşaltır; böylece aynı dosya yeniden seçilebilir. */
export function takeFiles(input: HTMLInputElement): File[] {
  const files = Array.from(input.files ?? []);
  input.value = '';
  return files;
}
