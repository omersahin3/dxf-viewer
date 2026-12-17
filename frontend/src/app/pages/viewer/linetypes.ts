import { DxfLinetypeShape } from '../../core/models';

/** Çizimin çizgi tipleri: desenler (küçük harfli ada göre) ve boyları, katmanların çizgi tipleri, genel ölçek. */
export interface Linetypes {
  patterns: Map<string, { pattern: number[]; length: number }>;
  /** Karmaşık çizgi tiplerinin şekil ve yazıları (küçük harfli ada göre). */
  shapes: Map<string, DxfLinetypeShape[]>;
  layers: Map<string, string>;
  scale: number;
}

/** Desen ekranda bundan kısaysa (piksel) çizgi düz çizilir: AutoCAD'de de çok sık desen düz görünür. */
export const MIN_PATTERN_PX = 4;

/**
 * Çizgi kalınlığının (mm'nin yüzde biri) ekrandaki genişliği, CSS pikseli: AutoCAD'in model alanındaki gibi
 * yakınlaştırmayla değişmez ve 96 dpi ekrandaki gerçek boyutudur (0,25 mm ≈ 1 piksel). En incesi 1 pikseldir;
 * aynı genişlikteki çizgiler birlikte çizilebilsin diye çeyrek piksele yuvarlanır.
 */
export function lineweightPixels(hundredths: number): number {
  return Math.max(1, Math.round((hundredths / 100) * (96 / 25.4) * 4) / 4);
}

/**
 * Çizgi tipi deseninin tuval kesik dizisi (piksel; k piksel / desen birimi): çizgi ve boşluklar sırayla, ilk öğe
 * çizgidir. Nokta (0) bir piksellik çizgidir; desen boşlukla başlıyorsa önüne boş bir çizgi konur, art arda gelen
 * aynı tür öğeler birleşir.
 */
export function dashArray(pattern: number[], k: number): number[] {
  const out: number[] = [];
  for (const e of pattern) {
    const on = e >= 0;
    const length = e === 0 ? 1 : Math.abs(e) * k;
    if (out.length % 2 === (on ? 0 : 1)) out.push(length);
    else if (out.length) out[out.length - 1] += length;
    else out.push(0, length);
  }
  // Tek sayıda öğede tuval diziyi iki kez yineler ve çizgi/boşluk sırası kayar: sona sıfır boşluk eklenir (son çizgi
  // bir sonraki desenin ilk çizgisine bitişir).
  if (out.length % 2) out.push(0);
  return out;
}

/**
 * Karmaşık çizgi tipinin ekrandaki deseni: dönemi ve öğelerinin bitiş konumları (piksel; tuvalin kesik dizisiyle
 * aynı, nokta bir piksel), şekil ve yazıları, piksel / desen birimi (f) ve şekillerin yerleşim noktasından en çok ne
 * kadar uzağa taştığı (margin, piksel).
 */
export interface ComplexPattern {
  period: number;
  ends: number[];
  shapes: DxfLinetypeShape[];
  f: number;
  margin: number;
}

/** Çizgi tipindeki yazı: sol alt köşesi (x, y) piksel, açı radyan (saat yönünün tersine), yükseklik piksel. */
export interface LinetypeLabel {
  text: string;
  x: number;
  y: number;
  angle: number;
  px: number;
  widthFactor: number;
  font?: string | null;
  color: string;
  alpha: number;
}

/** Bir karede en çok bu kadar çizgi tipi şekli ve yazısı çizilir; fazlası (çok uzak görünümde) atlanır. */
export const MAX_LINETYPE_SHAPES = 40000;

export function complexPattern(
  pattern: number[],
  shapes: DxfLinetypeShape[],
  f: number,
): ComplexPattern {
  const ends: number[] = [];
  let at = 0;
  for (const e of pattern) ends.push((at += e === 0 ? 1 : Math.abs(e) * f));
  const margin = Math.max(...shapes.map((s) => (s.extent + Math.abs(s.y ?? 0)) * f)) + 2;
  return { period: at, ends, shapes, f, margin };
}

/** Şeklin yerleştiği nokta ve oradaki çizgi yönü (birim vektör), ekran pikseli. */
export type PathPoint = [x: number, y: number, ux: number, uy: number];

/**
 * Yolun [from, to) aralığına (yolun başından piksel) düşen şekilleri sırayla verir: tuvalin kesikleri gibi desen yolun
 * başında başlar ve döner; şekil, öğesinin bittiği yerden x kadar ileridedir. emit yanlış dönerse durulur.
 * Aralık yolun başından ölçülür (from ≥ 0).
 */
function placeAlong(
  c: ComplexPattern,
  from: number,
  to: number,
  at: (d: number) => PathPoint,
  emit: (s: DxfLinetypeShape, p: PathPoint) => boolean,
): boolean {
  for (const s of c.shapes) {
    const offset = (c.ends[s.element] ?? 0) + (s.x ?? 0) * c.f;
    // Yalnızca yolun başından sonra başlayan dönemlerin şekilleri (önceki dönemin şekli yolun dışına taşardı).
    for (
      let d = Math.max(0, Math.ceil((from - offset) / c.period)) * c.period + offset;
      d < to;
      d += c.period
    )
      if (d >= from && !emit(s, at(d))) return false;
  }
  return true;
}

/** Doğru parçasının (x0, y0) + t (dx, dy) dikdörtgende kalan kısmı (Liang–Barsky); hiç kalmıyorsa boş. */
function clipSegment(
  x0: number,
  y0: number,
  dx: number,
  dy: number,
  [minX, minY, maxX, maxY]: number[],
): [number, number] | null {
  let t0 = 0,
    t1 = 1;
  const p = [-dx, dx, -dy, dy],
    q = [x0 - minX, maxX - x0, y0 - minY, maxY - y0];
  for (let i = 0; i < 4; i++) {
    if (p[i] === 0) {
      if (q[i] < 0) return null;
      continue;
    }
    const r = q[i] / p[i];
    if (p[i] < 0) {
      if (r > t1) return null;
      t0 = Math.max(t0, r);
    } else {
      if (r < t0) return null;
      t1 = Math.min(t1, r);
    }
  }
  return [t0, t1];
}

/** Şekilleri çoklu çizgi boyunca yerleştirir (ekran noktaları x, y, x, y…); yalnızca dikdörtgende görünen parçalarda. */
export function placeOnPolyline(
  c: ComplexPattern,
  pts: number[],
  rect: number[],
  emit: (s: DxfLinetypeShape, p: PathPoint) => boolean,
) {
  let base = 0;
  for (let i = 0; i + 3 < pts.length; i += 2) {
    const x0 = pts[i],
      y0 = pts[i + 1],
      dx = pts[i + 2] - x0,
      dy = pts[i + 3] - y0;
    const length = Math.hypot(dx, dy);
    const t = length > 0 ? clipSegment(x0, y0, dx, dy, rect) : null;
    if (t) {
      const ux = dx / length,
        uy = dy / length,
        start = base;
      const at = (d: number): PathPoint => [x0 + ux * (d - start), y0 + uy * (d - start), ux, uy];
      if (!placeAlong(c, base + t[0] * length, base + t[1] * length, at, emit)) return;
    }
    base += length;
  }
}

export const TAU = 2 * Math.PI;

/**
 * Şekilleri yay boyunca yerleştirir: merkez (cx, cy), yarıçap r (piksel), başlangıç açısı a1 ve açıların azaldığı
 * yönde sweep kadar (ekranda; tuvaldeki gibi). Yalnızca dikdörtgende görünebilecek açı aralığında: merkez dışarıdaysa
 * dikdörtgen merkezden π'den dar bir açıyla görünür.
 */
export function placeOnArc(
  c: ComplexPattern,
  cx: number,
  cy: number,
  r: number,
  a1: number,
  sweep: number,
  rect: number[],
  emit: (s: DxfLinetypeShape, p: PathPoint) => boolean,
) {
  const [minX, minY, maxX, maxY] = rect;
  if (r <= 0 || cx + r < minX || cx - r > maxX || cy + r < minY || cy - r > maxY) return;
  const at = (d: number): PathPoint => {
    const a = a1 - d / r,
      cos = Math.cos(a),
      sin = Math.sin(a);
    return [cx + r * cos, cy + r * sin, sin, -cos];
  };
  const ranges: [number, number][] = [];
  if (cx >= minX && cx <= maxX && cy >= minY && cy <= maxY) ranges.push([0, sweep]);
  else {
    const ref = Math.atan2((minY + maxY) / 2 - cy, (minX + maxX) / 2 - cx);
    const rel = [
      [minX, minY],
      [maxX, minY],
      [maxX, maxY],
      [minX, maxY],
    ].map(([x, y]) => ((((Math.atan2(y - cy, x - cx) - ref) % TAU) + 3 * Math.PI) % TAU) - Math.PI);
    const hi = ref + Math.max(...rel),
      span = Math.max(...rel) - Math.min(...rel);
    // Yay hi açısına başından (a1 - hi) / 2π artığı kadar dönünce varır, sonra span boyunca görünür kalır.
    const start = (((a1 - hi) % TAU) + TAU) % TAU;
    const add = (a: number, b: number) => {
      if (Math.min(sweep, b) > Math.max(0, a)) ranges.push([Math.max(0, a), Math.min(sweep, b)]);
    };
    add(start, start + span);
    if (start + span > TAU) add(0, start + span - TAU);
  }
  for (const [a, b] of ranges) if (!placeAlong(c, a * r, b * r, at, emit)) return;
}
