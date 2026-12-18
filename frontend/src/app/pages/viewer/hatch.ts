import { DxfEntity, DxfGradient, DxfHatchLine } from '../../core/models';
import { TRUE_COLOR } from './colors';
import { dashArray } from './linetypes';
import { Lang } from '../../core/i18n';

/** Desen iki çizgisi arasında ekranda bundan az piksel kalırsa çizgiler yerine alan yarı saydam doldurulur. */
export const MIN_HATCH_SPACING_PX = 3;

/** Bir taramada en çok bu kadar desen çizgisi çizilir; fazlasında alan yarı saydam doldurulur. */
export const MAX_HATCH_LINES = 6000;

/** Ekranda her iki yönde bundan küçük degrade, iki renginin ortasında düz dolgu olarak çizilir. */
export const MIN_GRADIENT_PX = 6;

/** Desen çizgi ailesinin yönü, normali ve iki çizgisi arasındaki (normal yönünde, işaretli) aralık. */
export function patternAxes(line: DxfHatchLine) {
  const a = (line.angle * Math.PI) / 180,
    dx = Math.cos(a),
    dy = Math.sin(a);
  return {
    dx,
    dy,
    spacing: -line.offset[0] * dy + line.offset[1] * dx,
    base: -line.base[0] * dy + line.base[1] * dx,
  };
}

/**
 * Tarama deseninin kesik dizisi (piksel): çizgi tipindeki gibi, ama noktaların bir piksellik boyu boşluklardan düşülür
 * ki desen boyu tam `length` piksel kalsın; yoksa uzun çizgilerde noktalar kayar ve komşu çizgilerle hizası bozulur.
 */
function patternDashes(dashes: number[], length: number, k: number): number[] {
  const out = dashArray(dashes, k);
  const gaps = out.reduce((sum, e, i) => sum + (i % 2 ? e : 0), 0);
  const excess = out.reduce((sum, e) => sum + e, 0) - length;
  if (excess > 0 && gaps > excess)
    return out.map((e, i) => (i % 2 ? (e * (gaps - excess)) / gaps : e));
  return out;
}

/** Kutudan (çizim birimi: minX, minY, maxX, maxY) geçen desen çizgilerinin ilk ve son adımı; geçen yoksa ilk > son. */
export function patternSteps(line: DxfHatchLine, box: number[]): [number, number] {
  const { dx, dy, spacing, base } = patternAxes(line);
  let lo = Infinity,
    hi = -Infinity;
  for (const x of [box[0], box[2]])
    for (const y of [box[1], box[3]]) {
      const c = (-x * dy + y * dx - base) / spacing;
      lo = Math.min(lo, c);
      hi = Math.max(hi, c);
    }
  return [Math.ceil(lo), Math.floor(hi)];
}

/**
 * Tarama deseninin çizgileri, taramanın halkalarına kırpılarak (çift-tek kuralı: adalar boş kalır). Her aileden
 * yalnızca görünen kutudan (`box`, çizim birimi) geçen çizgiler çizilir. Kesik düzeni her çizginin başlangıç noktasına
 * hizalıdır: çizgi desen boyunun bir katından başlatılır (kutu dışında kalan kısmı kırpılır).
 */
export function drawPattern(
  ctx: CanvasRenderingContext2D,
  v: DxfEntity,
  box: number[],
  view: { o: number; mx: number; my: number; w2: number; h2: number },
) {
  const { o, mx, my, w2, h2 } = view;
  const X = (x: number) => (x - mx) * o + w2,
    Y = (y: number) => h2 - (y - my) * o;
  const baseAlpha = ctx.globalAlpha;
  ctx.save();
  ctx.clip(ringPath(v, view), 'evenodd');
  for (const line of v.patternLines ?? []) {
    const [first, last] = patternSteps(line, box);
    const { dx, dy } = patternAxes(line);
    // Kesik düzeni ekranda çok kısaysa çizgi kesintisiz, kesiklerin kapladığı oranda soluk çizilir (noktalar,
    // kum ve çakıl desenleri uzaktan seyrek görünür).
    const period = line.dashes.reduce((sum, e) => sum + Math.abs(e), 0);
    const gapped = line.dashes.some((e) => e < 0);
    const dashed = gapped && period * o >= MIN_HATCH_SPACING_PX;
    const alpha =
      gapped && !dashed
        ? Math.max(0.15, line.dashes.reduce((sum, e) => sum + Math.max(e, 0), 0) / period)
        : 1;
    const path = new Path2D();
    for (let s = first; s <= last; s++) {
      const px = line.base[0] + s * line.offset[0],
        py = line.base[1] + s * line.offset[1];
      let t1 = Infinity,
        t2 = -Infinity;
      for (const x of [box[0], box[2]])
        for (const y of [box[1], box[3]]) {
          const t = (x - px) * dx + (y - py) * dy;
          t1 = Math.min(t1, t);
          t2 = Math.max(t2, t);
        }
      if (dashed) t1 = Math.floor(t1 / period) * period;
      path.moveTo(X(px + t1 * dx), Y(py + t1 * dy));
      path.lineTo(X(px + t2 * dx), Y(py + t2 * dy));
    }
    ctx.setLineDash(dashed ? patternDashes(line.dashes, period * o, o) : []);
    ctx.globalAlpha = baseAlpha * alpha;
    ctx.stroke(path);
  }
  ctx.restore();
}

/** Taramanın sınır halkaları ekran yolunda; çift-tek kuralıyla doldurulunca adalar boş kalır. */
export function ringPath(
  v: DxfEntity,
  view: { o: number; mx: number; my: number; w2: number; h2: number },
): Path2D {
  const { o, mx, my, w2, h2 } = view;
  const n = v.points,
    rings = v.rings?.length ? v.rings : [0];
  const path = new Path2D();
  rings.forEach((start, h) => {
    const end = rings[h + 1] ?? n.length;
    path.moveTo((n[start][0] - mx) * o + w2, h2 - (n[start][1] - my) * o);
    for (let t = start + 1; t < end; t++)
      path.lineTo((n[t][0] - mx) * o + w2, h2 - (n[t][1] - my) * o);
    path.closePath();
  });
  return path;
}

/** Degrade türlerinin adları (AutoCAD'in Degrade sekmesindeki dokuz degrade). */
export const GRADIENT_NAMES: Record<string, Record<Lang, string>> = {
  LINEAR: { tr: 'Doğrusal', en: 'Linear' },
  CYLINDER: { tr: 'Silindir', en: 'Cylinder' },
  INVCYLINDER: { tr: 'Ters silindir', en: 'Inverted cylinder' },
  SPHERICAL: { tr: 'Küre', en: 'Spherical' },
  INVSPHERICAL: { tr: 'Ters küre', en: 'Inverted spherical' },
  HEMISPHERICAL: { tr: 'Yarım küre', en: 'Hemispherical' },
  INVHEMISPHERICAL: { tr: 'Ters yarım küre', en: 'Inverted hemispherical' },
  CURVED: { tr: 'Eğri', en: 'Curved' },
  INVCURVED: { tr: 'Ters eğri', en: 'Inverted curved' },
};

/** Degradenin rengi: gerçek renk olduğu gibi (açık zeminde beyaz uç da beyazdır), ACI ekran paletinden. */
export function gradientColor(color: number, aci: (color: number) => string): string {
  return color >= TRUE_COLOR
    ? '#' + (color - TRUE_COLOR).toString(16).padStart(6, '0')
    : aci(color);
}

/** İki #rrggbb rengin karışımı: k = 0 ilki, 1 ikincisi. */
export function mixColors(a: string, b: string, k: number): string {
  const x = parseInt(a.slice(1, 7), 16),
    y = parseInt(b.slice(1, 7), 16);
  return (
    '#' +
    [16, 8, 0]
      .map((s) =>
        Math.round(((x >> s) & 255) * (1 - k) + ((y >> s) & 255) * k)
          .toString(16)
          .padStart(2, '0'),
      )
      .join('')
  );
}

/** Tek renkli degradenin ikinci rengi: açıklık 0,5 rengin kendisi, 1'e doğru beyaza, 0'a doğru siyaha karışır. */
export function tintColor(hex: string, tint: number): string {
  return mixColors(hex, tint >= 0.5 ? '#ffffff' : '#000000', Math.min(1, Math.abs(tint - 0.5) * 2));
}

/** Degradenin iki ekran rengi; ACI renkleri (katmana göre olanlar dahil) `aci` ile çevrilir. */
export function gradientColors(g: DxfGradient, aci: (color: number) => string): [string, string] {
  const c1 = gradientColor(g.color1, aci);
  return [c1, g.color2 != null ? gradientColor(g.color2, aci) : tintColor(c1, g.tint ?? 1)];
}

/**
 * Degrade dolgu, AutoCAD'in degradelerine yakın: degrade, açısı yönündeki eksen (x, sağ) ve ona dik "yukarı" eksenle
 * (y) sınırın kapsadığı dikdörtgene oturtulur; bu çerçevede x ve y −1..1 aralığındadır, alan sınıra kırpılarak
 * doldurulur. Doğrusalda ilk renk solda, ikincisi sağda; silindir, küre, yarım küre ve eğride ikinci renk ortada (küre),
 * altta (yarım küre, eğri) ya da ortadaki şeritte (silindir) parlar, ters türlerde renkler yer değiştirir. Ortalanmamış
 * degradede (shift) parlak bölge sola ve yukarı kayar.
 */
export function drawGradient(
  ctx: CanvasRenderingContext2D,
  v: DxfEntity,
  c1: string,
  c2: string,
  view: { o: number; mx: number; my: number; w2: number; h2: number },
) {
  const g = v.gradient!;
  const { o, mx, my, w2, h2 } = view;
  const path = ringPath(v, view);
  const a = ((g.angle ?? 0) * Math.PI) / 180;
  const ux = Math.cos(a),
    uy = Math.sin(a);
  // "Yukarı" ekseni açının 90° saat yönünün tersindedir; aynalı blokta öbür yandadır.
  const vx = g.mirrored ? uy : -uy,
    vy = g.mirrored ? -ux : ux;
  let u1 = Infinity,
    u2 = -Infinity,
    v1 = Infinity,
    v2 = -Infinity;
  for (const [x, y] of v.points) {
    const pu = x * ux + y * uy,
      pv = x * vx + y * vy;
    if (pu < u1) u1 = pu;
    if (pu > u2) u2 = pu;
    if (pv < v1) v1 = pv;
    if (pv > v2) v2 = pv;
  }
  const hu = ((u2 - u1) / 2) * o,
    hv = ((v2 - v1) / 2) * o;
  if (!(hu > 0.01 && hv > 0.01)) {
    ctx.fillStyle = c1;
    ctx.fill(path, 'evenodd');
    return;
  }
  const cu = (u1 + u2) / 2,
    cv = (v1 + v2) / 2;
  const cx = (cu * ux + cv * vx - mx) * o + w2,
    cy = h2 - (cu * uy + cv * vy - my) * o;
  ctx.save();
  ctx.clip(path, 'evenodd');
  // Çerçeveden ekrana: x ekseni degrade yönü, y ekseni "yukarı" (ekranda y aşağı doğrudur).
  ctx.transform(hu * ux, -hu * uy, hv * vx, -hv * vy, cx, cy);
  const d = Math.min(1, Math.max(0, g.shift ?? 0)) / 2;
  const kind = g.name.startsWith('INV') ? g.name.slice(3) : g.name;
  const [inner, outer] = g.name.startsWith('INV') ? [c1, c2] : [c2, c1];
  let fill: CanvasGradient;
  switch (kind) {
    case 'CYLINDER':
      fill = ctx.createLinearGradient(-1, 0, 1, 0);
      fill.addColorStop(0, outer);
      fill.addColorStop((1 - d) / 2, inner);
      fill.addColorStop(1, outer);
      break;
    case 'SPHERICAL':
      fill = ctx.createRadialGradient(-d, d, 0, -d, d, 1 + d);
      fill.addColorStop(0, inner);
      fill.addColorStop(1, outer);
      break;
    case 'HEMISPHERICAL':
      fill = ctx.createRadialGradient(-d, -1, 0, -d, -1, 2);
      fill.addColorStop(0, inner);
      fill.addColorStop(1, outer);
      break;
    case 'CURVED':
      // Altın çok altındaki merkezden halkalar: renk alttan üste geçer, şeritler kenarlara doğru kavislenir.
      fill = ctx.createRadialGradient(-d, -3, 2, -d, -3, 4);
      fill.addColorStop(0, inner);
      fill.addColorStop(1, outer);
      break;
    default:
      fill = ctx.createLinearGradient(-1 - d, 0, 1 - d, 0);
      fill.addColorStop(0, c1);
      fill.addColorStop(1, c2);
  }
  ctx.fillStyle = fill;
  ctx.fillRect(-1.05, -1.05, 2.1, 2.1);
  ctx.restore();
}
