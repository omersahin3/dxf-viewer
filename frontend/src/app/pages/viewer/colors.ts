/** AutoCAD renk indeksi (ACI) → ekran rengi. Açık zeminde okunabilirlik için sarı/camgöbeği koyulaştırıldı. */
const ACI_LIGHT: Record<number, string> = {
  1: '#d32f2f',
  2: '#b8860b',
  3: '#2e7d32',
  4: '#00838f',
  5: '#1565c0',
  6: '#ad1457',
  7: '#1f2937',
  8: '#6b7280',
  9: '#9ca3af',
};

const ACI_DARK: Record<number, string> = {
  1: '#f87171',
  2: '#facc15',
  3: '#4ade80',
  4: '#22d3ee',
  5: '#60a5fa',
  6: '#f472b6',
  7: '#e5e7eb',
  8: '#9ca3af',
  9: '#6b7280',
};

/**
 * 10–255 arası ACI renkleri AutoCAD paletinin düzeniyle üretilir: 10–249'da 24 ton (15°'lik), her tonda 5 parlaklık ×
 * tam/yarı doygunluk; 250–255 gri tonları. Açık zeminde parlak renkler okunabilirlik için koyulaştırılır.
 */
function aciPalette(dark: boolean): string[] {
  const p: string[] = [];
  const hex = (r: number, g: number, b: number) =>
    '#' +
    [r, g, b]
      .map((c) =>
        Math.round(c * 255)
          .toString(16)
          .padStart(2, '0'),
      )
      .join('');
  for (let i = 10; i < 250; i++) {
    const hue = Math.floor((i - 10) / 10) * 15,
      k = (i - 10) % 10;
    let v = [1, 0.8, 0.6, 0.5, 0.3][k >> 1];
    const s = k % 2 ? 0.5 : 1;
    if (!dark) v *= 0.7;
    const f = (n: number) => {
      const x = (n + hue / 60) % 6;
      return v - v * s * Math.max(0, Math.min(x, 4 - x, 1));
    };
    p[i] = hex(f(5), f(3), f(1));
  }
  [0.2, 0.31, 0.43, 0.55, 0.67, 0.8].forEach(
    (g, j) => (p[250 + j] = hex(dark ? g : g * 0.8, dark ? g : g * 0.8, dark ? g : g * 0.8)),
  );
  return p;
}

const ACI_LIGHT_FULL = Object.assign(aciPalette(false), ACI_LIGHT);

const ACI_DARK_FULL = Object.assign(aciPalette(true), ACI_DARK);

/** Gerçek renk bayrağı: renk değeri 16777216 + 0xRRGGBB (DXF 420); altındakiler ACI dizinidir. */
export const TRUE_COLOR = 0x1000000;

/** Sabit renk bayrağı (gerçek renkle birlikte): OLE önizleme resimleri, zemine göre ters çevrilmez. */
const FIXED_COLOR = 0x2000000;

/**
 * Gerçek rengin ekran rengi: malzeme rengi olarak seçildiği için (cephe kaplaması, derz, sıva…) AutoCAD'deki gibi
 * olduğu gibi gösterilir. Yalnızca zeminle neredeyse aynı olanların (koyu zeminde siyah, açık zeminde beyaz) açıklığı,
 * AutoCAD'in 7 numaralı rengi gibi, tonu korunarak ters çevrilir; yoksa hiç görünmezlerdi. Sabit renkler (OLE
 * nesnelerinin beyaz zeminli önizleme resmi) AutoCAD'deki gibi olduğu gibi kalır.
 */
function trueColor(color: number, dark: boolean): string {
  let r = (color >> 16) & 255,
    g = (color >> 8) & 255,
    b = color & 255;
  const max = Math.max(r, g, b),
    min = Math.min(r, g, b);
  const lightness = (max + min) / 510;
  if (!(color & FIXED_COLOR) && (dark ? lightness < 0.05 : lightness > 0.95)) {
    // HSL'de açıklığı l → 1 − l yapmak her kanala aynı kaymayı ekler (ton ve doygunluk değişmez).
    const shift = 255 - max - min;
    [r, g, b] = [r + shift, g + shift, b + shift];
  }
  return '#' + [r, g, b].map((c) => c.toString(16).padStart(2, '0')).join('');
}

/** Renk değerinin (ACI ya da gerçek renk) ekran rengi; tanımsızsa boş. */
export function screenColor(color: number, dark: boolean): string | undefined {
  return color >= TRUE_COLOR
    ? trueColor(color, dark)
    : (dark ? ACI_DARK_FULL : ACI_LIGHT_FULL)[color];
}

/** Gerçek rengin RGB bileşenleri. */
export function rgbText(color: number) {
  const v = color - TRUE_COLOR;
  return `RGB ${(v >> 16) & 255}, ${(v >> 8) & 255}, ${v & 255}`;
}

/** Katman ya da nesne renginin ekrandaki karşılığı; çözülemeyen renk gri. */
export const layerColor = (color: number, dark: boolean) => screenColor(color, dark) ?? '#6b7280';

/** Sistem koyu temada mı (çizim renkleri ona göre seçilir). */
export const prefersDark = () => matchMedia('(prefers-color-scheme: dark)').matches;
