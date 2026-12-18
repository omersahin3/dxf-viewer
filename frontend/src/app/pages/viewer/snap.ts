import type { DxfEntity } from '../../core/models';
import { tv } from './texts';

/** Nesneye yakalama türleri: uç nokta, orta nokta, merkez, kesişim. */
export type SnapKind = 'end' | 'mid' | 'center' | 'intersection';

const SNAP_TEXTS = {
  end: 'snapEnd',
  mid: 'snapMid',
  center: 'snapCenter',
  intersection: 'snapIntersection',
} as const satisfies Record<SnapKind, Parameters<typeof tv>[0]>;

/** Yakalama türünün seçili dildeki adı. */
export const snapLabel = (kind: SnapKind) => tv(SNAP_TEXTS[kind]);

/** Yakalama türleri, menüdeki sırayla; etiket okunduğu anda seçili dildedir. */
export const SNAP_KINDS: { readonly kind: SnapKind; readonly label: string }[] = (
  Object.keys(SNAP_TEXTS) as SnapKind[]
).map((kind) => ({
  kind,
  get label() {
    return snapLabel(kind);
  },
}));

export interface SnapPoint {
  x: number;
  y: number;
  kind: SnapKind;
}

/** Yakalamada aranan varlık kümesi (açık proje ya da üst üste açılan disiplin) ve varlık sınır kutuları (minX, minY, maxX, maxY). */
export interface SnapSource {
  entities: DxfEntity[];
  boxes: Float64Array;
  hidden?: Set<string>;
}

type Segment = [number, number, number, number];
interface Curve {
  cx: number;
  cy: number;
  r: number;
  /** Yayın başlangıç ve bitiş açısı (derece, saat yönünün tersine); çemberde yok. */
  start?: number;
  end?: number;
}

/** Eşit uzaklıkta öncelik: uç nokta ve kesişim, sonra merkez, sonra orta nokta. */
const PRIORITY: Record<SnapKind, number> = { end: 0, intersection: 1, center: 2, mid: 3 };
/** Kesişim aramasında en çok segment (çok yoğun yerde çiftlerin sayısı sınırlı kalsın). */
const MAX_SEGMENTS = 400;

/** Kenarları noktalarla verilen ama gerçek köşesi olmayan (örneklenmiş) türler: yalnızca uçları yakalanır. */
const SAMPLED = new Set(['SPLINE', 'ELLIPSE']);
/** Orta noktası anlamlı olan türler. */
const WITH_MIDPOINTS = new Set(['LINE', 'LWPOLYLINE', 'POLYLINE', 'LEADER']);

const onArc = (degrees: number, start: number, end: number) => {
  const n = (a: number) => ((a % 360) + 360) % 360;
  const [a, s, e] = [n(degrees), n(start), n(end)];
  return s <= e ? a >= s && a <= e : a >= s || a <= e;
};

/**
 * (x, y) noktasına <paramref name="tolerance"/> (çizim birimi) içindeki en yakın yakalama noktası. Varlıklar sınır
 * kutusuyla elenir; gizli katmanlardaki varlıklar atlanır. Kesişimler imlecin çevresindeki segment ve yaylar arasında
 * aranır. Yay ve çemberin merkezi, imleç çemberin üzerindeyken de yakalanır (AutoCAD'deki gibi).
 */
export function findSnap(
  sources: SnapSource[],
  x: number,
  y: number,
  tolerance: number,
  enabled: ReadonlySet<SnapKind>,
): SnapPoint | null {
  if (!enabled.size || tolerance <= 0) return null;
  const x1 = x - tolerance,
    y1 = y - tolerance,
    x2 = x + tolerance,
    y2 = y + tolerance;
  let best: SnapPoint | null = null;
  let bestScore = Infinity;
  const consider = (
    px: number,
    py: number,
    kind: SnapKind,
    distance = Math.hypot(px - x, py - y),
  ) => {
    if (!enabled.has(kind) || distance > tolerance) return;
    // Uzaklık önce, eşitlikte tür önceliği.
    const score = distance + PRIORITY[kind] * tolerance * 1e-6;
    if (score < bestScore) {
      bestScore = score;
      best = { x: px, y: py, kind };
    }
  };
  const segments: Segment[] = [];
  const curves: Curve[] = [];
  const near = (s: Segment) =>
    Math.max(s[0], s[2]) >= x1 &&
    Math.min(s[0], s[2]) <= x2 &&
    Math.max(s[1], s[3]) >= y1 &&
    Math.min(s[1], s[3]) <= y2;

  for (const source of sources) {
    const { entities, boxes, hidden } = source;
    for (let i = 0; i < entities.length; i++) {
      const j = i * 4;
      if (boxes[j] > x2 || boxes[j + 2] < x1 || boxes[j + 1] > y2 || boxes[j + 3] < y1) continue;
      const v = entities[i];
      if (hidden?.has(v.layer) || !v.points.length) continue;
      const p = v.points;
      if (v.type === 'CIRCLE' || v.type === 'ARC') {
        if (!v.radius) continue;
        const [cx, cy] = p[0];
        const r = v.radius;
        const arc = v.type === 'ARC' ? { start: v.startAngle ?? 0, end: v.endAngle ?? 360 } : {};
        curves.push({ cx, cy, r, ...arc });
        const edge = Math.abs(Math.hypot(x - cx, y - cy) - r);
        const angle = (Math.atan2(y - cy, x - cx) * 180) / Math.PI;
        // Merkez: merkezin yakınında ya da imleç kenarın üzerindeyken (uç ve kesişimden sonra gelsin diye toleransın sonunda).
        consider(cx, cy, 'center');
        if (edge <= tolerance && (v.type === 'CIRCLE' || onArc(angle, arc.start!, arc.end!)))
          consider(cx, cy, 'center', tolerance * 0.999);
        if (v.type === 'ARC') {
          const point = (deg: number) =>
            [
              cx + r * Math.cos((deg * Math.PI) / 180),
              cy + r * Math.sin((deg * Math.PI) / 180),
            ] as const;
          const sweep = (((arc.end! - arc.start!) % 360) + 360) % 360 || 360;
          consider(...point(arc.start!), 'end');
          consider(...point(arc.end!), 'end');
          consider(...point(arc.start! + sweep / 2), 'mid');
        }
        continue;
      }
      if (v.type === 'TEXT' || v.type === 'MTEXT') continue;
      if (v.type === 'POINT') {
        consider(p[0][0], p[0][1], 'end');
        continue;
      }
      // Çizgi benzerleri: köşeler (örneklenmiş eğrilerde yalnızca iki uç), kenar ortaları, kesişim için yakındaki kenarlar.
      const sampled = SAMPLED.has(v.type);
      const fill = v.type === 'HATCH' || v.type === 'SOLID' || v.type === 'WIPEOUT';
      const rings = v.rings?.length ? v.rings : [0];
      for (let h = 0; h < rings.length; h++) {
        const start = rings[h],
          end = rings[h + 1] ?? p.length;
        const closed = fill || !!v.isClosed;
        if (sampled) {
          consider(p[start][0], p[start][1], 'end');
          if (!closed) consider(p[end - 1][0], p[end - 1][1], 'end');
        } else for (let t = start; t < end; t++) consider(p[t][0], p[t][1], 'end');
        const last = closed && end - start > 2 ? end : end - 1;
        for (let t = start; t < last; t++) {
          const a = p[t],
            b = p[t + 1 < end ? t + 1 : start];
          const s: Segment = [a[0], a[1], b[0], b[1]];
          if (!near(s)) continue;
          if (WITH_MIDPOINTS.has(v.type)) consider((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, 'mid');
          if (segments.length < MAX_SEGMENTS) segments.push(s);
        }
      }
    }
  }

  if (enabled.has('intersection')) {
    for (let i = 0; i < segments.length; i++) {
      for (let k = i + 1; k < segments.length; k++) {
        const q = segmentIntersection(segments[i], segments[k]);
        if (q) consider(q[0], q[1], 'intersection');
      }
      for (const c of curves)
        for (const q of segmentCurveIntersections(segments[i], c))
          consider(q[0], q[1], 'intersection');
    }
  }
  return best;
}

/** İki segmentin kesişimi (uçlar dahil); paralel ya da kesişmiyorsa null. */
export function segmentIntersection(
  [ax, ay, bx, by]: Segment,
  [cx, cy, dx, dy]: Segment,
): [number, number] | null {
  const rx = bx - ax,
    ry = by - ay,
    sx = dx - cx,
    sy = dy - cy;
  const denominator = rx * sy - ry * sx;
  if (Math.abs(denominator) < 1e-12 * (Math.hypot(rx, ry) * Math.hypot(sx, sy) || 1)) return null;
  const t = ((cx - ax) * sy - (cy - ay) * sx) / denominator;
  const u = ((cx - ax) * ry - (cy - ay) * rx) / denominator;
  const e = 1e-9;
  return t >= -e && t <= 1 + e && u >= -e && u <= 1 + e ? [ax + t * rx, ay + t * ry] : null;
}

/** Segmentin çember ya da yayla kesişimleri. */
export function segmentCurveIntersections([ax, ay, bx, by]: Segment, c: Curve): [number, number][] {
  const dx = bx - ax,
    dy = by - ay;
  const fx = ax - c.cx,
    fy = ay - c.cy;
  const a = dx * dx + dy * dy;
  if (a === 0) return [];
  const b = 2 * (fx * dx + fy * dy);
  const cc = fx * fx + fy * fy - c.r * c.r;
  const disc = b * b - 4 * a * cc;
  if (disc < 0) return [];
  const root = Math.sqrt(disc);
  const result: [number, number][] = [];
  for (const t of disc === 0 ? [-b / (2 * a)] : [(-b - root) / (2 * a), (-b + root) / (2 * a)]) {
    if (t < -1e-9 || t > 1 + 1e-9) continue;
    const px = ax + t * dx,
      py = ay + t * dy;
    if (
      c.start !== undefined &&
      !onArc((Math.atan2(py - c.cy, px - c.cx) * 180) / Math.PI, c.start, c.end!)
    )
      continue;
    result.push([px, py]);
  }
  return result;
}
