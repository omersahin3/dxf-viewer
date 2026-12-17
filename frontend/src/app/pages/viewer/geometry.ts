import { DxfBox, DxfEntity, DxfViewport } from '../../core/models';
import { textBlock } from './text';
import { Point } from './types';

/**
 * Çember ya da yayın (açılar derece, saat yönünün tersine) sınır kutusu: uç noktalar ve yayın geçtiği eksen uçları.
 * Merkez ± yarıçap, çok büyük yarıçaplı neredeyse düz yaylarda kutuyu gereksiz yere çizimin dışına taşır.
 */
function circularExtent(
  [cx, cy]: [number, number],
  radius: number,
  start?: number | null,
  end?: number | null,
): number[] {
  const r = Math.abs(radius);
  if (start == null || end == null) return [cx - r, cy - r, cx + r, cy + r];
  let sweep = (end - start) % 360;
  if (sweep <= 0) sweep += 360;
  const angles = [start, start + sweep];
  const from = ((start % 360) + 360) % 360;
  for (let axis = 0; axis < 360; axis += 90)
    if ((axis - from + 360) % 360 < sweep) angles.push(axis);
  const xs = angles.map((a) => cx + r * Math.cos((a * Math.PI) / 180));
  const ys = angles.map((a) => cy + r * Math.sin((a * Math.PI) / 180));
  return [Math.min(...xs), Math.min(...ys), Math.max(...xs), Math.max(...ys)];
}

/** Varlık başına sınır kutusu (minX, minY, maxX, maxY); her varlık listesi için bir kez hesaplanır. */
export function boxes(entities: DxfEntity[]): Float64Array {
  const k = new Float64Array(entities.length * 4);
  entities.forEach((v, i) => {
    let x1 = Infinity,
      y1 = Infinity,
      x2 = -Infinity,
      y2 = -Infinity;
    for (const [x, y] of v.points) {
      if (x < x1) x1 = x;
      if (x > x2) x2 = x;
      if (y < y1) y1 = y;
      if (y > y2) y2 = y;
    }
    if (v.radius && v.points.length) {
      k.set(
        circularExtent(
          v.points[0],
          v.radius,
          v.type === 'ARC' ? v.startAngle : null,
          v.type === 'ARC' ? v.endAngle : null,
        ),
        i * 4,
      );
      return;
    }
    // Geniş çoklu çizgi noktalarının iki yanına yarı genişliği kadar taşar.
    if (v.widths?.length) {
      const half = v.widths.reduce((a, b) => Math.max(a, b), 0) / 2;
      [x1, y1, x2, y2] = [x1 - half, y1 - half, x2 + half, y2 + half];
    }
    const h = v.type === 'TEXT' || v.type === 'MTEXT' ? (v.height ?? 0) : 0;
    if (!h) {
      k.set([x1, y1, x2, y2], i * 4);
      return;
    }
    const b = textBlock(v);
    // Dönük yazı her yöne uzayabilir; kutu yazının en uzun kenarı kadar genişletilir.
    const r = b.width + b.height;
    if (v.angle) k.set([x1 - r, y1 - r, x2 + r, y2 + r], i * 4);
    else
      k.set([x1 + b.left, y1 + b.bottom, x2 + b.left + b.width, y2 + b.bottom + b.height], i * 4);
  });
  return k;
}

export const contains = (outer: DxfBox, inner: DxfBox) =>
  inner.minX >= outer.minX &&
  inner.minY >= outer.minY &&
  inner.maxX <= outer.maxX &&
  inner.maxY <= outer.maxY;

/** Görünüm penceresinde kağıttaki noktanın modeldeki karşılığı (pencere ölçeği ve dönüşüyle). */
export function paperToModel(vp: DxfViewport, x: number, y: number): Point {
  const t = (-(vp.twist ?? 0) * Math.PI) / 180;
  const c = Math.cos(t) / vp.scale,
    s = Math.sin(t) / vp.scale;
  const dx = x - vp.center[0],
    dy = y - vp.center[1];
  return { x: vp.viewCenter[0] + c * dx - s * dy, y: vp.viewCenter[1] + s * dx + c * dy };
}

/** Model noktasının pencereden kâğıda düştüğü yer (paperToModel'in tersi). */
export function modelToPaper(vp: DxfViewport, x: number, y: number): Point {
  const t = ((vp.twist ?? 0) * Math.PI) / 180;
  const c = Math.cos(t) * vp.scale,
    s = Math.sin(t) * vp.scale;
  const dx = x - vp.viewCenter[0],
    dy = y - vp.viewCenter[1];
  return { x: vp.center[0] + c * dx - s * dy, y: vp.center[1] + s * dx + c * dy };
}

/** Pencerenin kağıttaki sınırı: kırpma çokgeni ya da dikdörtgeni. */
export function viewportOutline(vp: DxfViewport): [number, number][] {
  if (vp.clip?.length) return vp.clip;
  const [cx, cy] = vp.center,
    w = vp.width / 2,
    h = vp.height / 2;
  return [
    [cx - w, cy - h],
    [cx + w, cy - h],
    [cx + w, cy + h],
    [cx - w, cy + h],
  ];
}

/** Kağıttaki nokta pencerenin içinde mi (çift-tek kuralıyla). */
export function insideViewport(vp: DxfViewport, x: number, y: number): boolean {
  const n = viewportOutline(vp);
  let inside = false;
  for (let i = 0, j = n.length - 1; i < n.length; j = i++)
    if (
      n[i][1] > y !== n[j][1] > y &&
      x < ((n[j][0] - n[i][0]) * (y - n[i][1])) / (n[j][1] - n[i][1]) + n[i][0]
    )
      inside = !inside;
  return inside;
}
