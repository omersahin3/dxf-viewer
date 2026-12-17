import { DxfBox, DxfEntity, Markup, MarkupKind } from '../../core/models';

/** İşaretleme araçları (REQ-M05-28), araç çubuğundaki sırayla; araç çubuğunda kısa adlarıyla. */
export const MARKUP_TOOLS: {
  kind: MarkupKind;
  icon: string;
  short: string;
  label: string;
  hint: string;
}[] = [
  { kind: 'pin', icon: '📌', short: 'Not', label: 'Not', hint: 'Tıklanan noktaya not bırak' },
  {
    kind: 'line',
    icon: '╱',
    short: 'Çizgi',
    label: 'Çizgi',
    hint: 'Başlangıç ve bitiş noktasına tıklayın',
  },
  {
    kind: 'polyline',
    icon: '⌇',
    short: 'Çoklu',
    label: 'Çoklu çizgi',
    hint: 'Köşelere tıklayın; çift tıklama ya da Enter bitirir, Geri son köşeyi siler',
  },
  {
    kind: 'rect',
    icon: '▭',
    short: 'Dikdörtgen',
    label: 'Dikdörtgen',
    hint: 'İki karşı köşeye tıklayın',
  },
  {
    kind: 'circle',
    icon: '◯',
    short: 'Daire',
    label: 'Daire',
    hint: 'Merkeze, sonra çember üzerindeki bir noktaya tıklayın',
  },
  {
    kind: 'cloud',
    icon: '☁',
    short: 'Bulut',
    label: 'Revizyon bulutu',
    hint: 'Bulutun iki karşı köşesine tıklayın',
  },
  { kind: 'arrow', icon: '➚', short: 'Ok', label: 'Ok', hint: 'Okun başına, sonra ucuna tıklayın' },
  {
    kind: 'freehand',
    icon: '✎',
    short: 'Serbest',
    label: 'Serbest çizim',
    hint: 'Basılı tutup sürükleyerek çizin',
  },
  {
    kind: 'text',
    icon: 'T',
    short: 'Metin',
    label: 'Metin',
    hint: 'Metnin yazılacağı yere tıklayın',
  },
  {
    kind: 'dimension',
    icon: '↔',
    short: 'Ölçü',
    label: 'Ölçü',
    hint: 'Ölçünün iki ucuna tıklayın',
  },
  {
    kind: 'highlight',
    icon: '🖍',
    short: 'Vurgula',
    label: 'Nesne vurgulama',
    hint: 'Renklendirilecek nesneye tıklayın',
  },
];

export const MARKUP_LABELS = Object.fromEntries(
  MARKUP_TOOLS.map((t) => [t.kind, t.label]),
) as Record<MarkupKind, string>;
export const MARKUP_ICONS = Object.fromEntries(MARKUP_TOOLS.map((t) => [t.kind, t.icon])) as Record<
  MarkupKind,
  string
>;

/** İşaretleme renkleri: kırmızı, turuncu, sarı, yeşil, mavi, mor. */
export const MARKUP_COLORS = ['#e11d48', '#ea580c', '#ca8a04', '#16a34a', '#2563eb', '#9333ea'];

/** İki noktayla tamamlanan araçlar. */
export const TWO_POINT_KINDS: MarkupKind[] = [
  'line',
  'rect',
  'circle',
  'cloud',
  'arrow',
  'dimension',
];

/** Şeklin geometrisi (çizim koordinatı); vurgulamada nesnenin kopyası. */
export interface MarkupGeometry {
  points: [number, number][];
  height?: number;
  entity?: DxfEntity;
  /** Vurgulanan nesne, görüntüleyicinin toplu çizimine verilecek dizi olarak (aynı dizi her karede kullanılır). */
  entities?: DxfEntity[];
}

const parsed = new WeakMap<Markup, MarkupGeometry | null>();

/** Kaydedilmiş işaretlemenin geometrisi (bir kez çözülür); not iğnesinde ya da okunamazsa null. */
export function markupGeometry(m: Markup): MarkupGeometry | null {
  if (!m.kind || !m.shape) return null;
  if (parsed.has(m)) return parsed.get(m)!;
  let g: MarkupGeometry | null;
  try {
    const raw = JSON.parse(m.shape) as MarkupGeometry;
    g = raw.entity
      ? { points: raw.entity.points, entity: raw.entity, entities: [raw.entity] }
      : raw;
  } catch {
    g = null;
  }
  parsed.set(m, g);
  return g;
}

/** Şeklin sınır kutusu (çizim koordinatı). */
export function geometryBounds(kind: MarkupKind, g: MarkupGeometry): DxfBox | null {
  const p = g.points;
  if (!p.length) return null;
  if (kind === 'circle' && p.length === 2) {
    const r = Math.hypot(p[1][0] - p[0][0], p[1][1] - p[0][1]);
    return { minX: p[0][0] - r, minY: p[0][1] - r, maxX: p[0][0] + r, maxY: p[0][1] + r };
  }
  const xs = p.map((q) => q[0]),
    ys = p.map((q) => q[1]);
  const box = {
    minX: Math.min(...xs),
    minY: Math.min(...ys),
    maxX: Math.max(...xs),
    maxY: Math.max(...ys),
  };
  if (kind === 'text' && g.height) box.maxY += g.height;
  return box;
}

type ToScreen = (x: number, y: number) => [number, number];

/**
 * İşaretlemeyi çizer (vurgulama dışında; o, nesnenin kendi biçimiyle görüntüleyicide çizilir). <paramref name="k"/>
 * çizim biriminin ekran pikseli; metin ve bulut kavisleri çizimle büyüyüp küçülür, çizgi kalınlığı ve ok ucu sabittir.
 * <paramref name="length"/> ölçü yazısını biçimler.
 */
export function drawMarkupShape(
  ctx: CanvasRenderingContext2D,
  kind: MarkupKind,
  g: MarkupGeometry,
  toScreen: ToScreen,
  k: number,
  color: string,
  halo: string,
  length: (n: number) => string,
  text?: string,
) {
  const s = g.points.map(([x, y]) => toScreen(x, y));
  if (!s.length) return;
  ctx.strokeStyle = color;
  ctx.fillStyle = color;
  ctx.lineWidth = 2;
  ctx.lineJoin = 'round';
  ctx.lineCap = 'round';
  ctx.beginPath();
  switch (kind) {
    case 'line':
    case 'polyline':
    case 'freehand':
    case 'arrow':
      s.forEach(([x, y], i) => (i ? ctx.lineTo(x, y) : ctx.moveTo(x, y)));
      ctx.stroke();
      if (kind === 'arrow' && s.length > 1) arrowHead(ctx, s[s.length - 2], s[s.length - 1], 13);
      break;
    case 'rect': {
      if (s.length < 2) break;
      ctx.strokeRect(
        Math.min(s[0][0], s[1][0]),
        Math.min(s[0][1], s[1][1]),
        Math.abs(s[1][0] - s[0][0]),
        Math.abs(s[1][1] - s[0][1]),
      );
      break;
    }
    case 'circle': {
      if (s.length < 2) break;
      ctx.arc(s[0][0], s[0][1], Math.hypot(s[1][0] - s[0][0], s[1][1] - s[0][1]), 0, Math.PI * 2);
      ctx.stroke();
      break;
    }
    case 'cloud':
      if (s.length >= 2) cloud(ctx, s[0], s[1]);
      break;
    case 'dimension':
      if (s.length >= 2) {
        const [a, b] = s;
        const world = Math.hypot(g.points[1][0] - g.points[0][0], g.points[1][1] - g.points[0][1]);
        dimension(ctx, a, b, length(world), halo);
      }
      break;
    case 'text': {
      if (!text) break;
      const size = Math.max(6, (g.height ?? 0) * k);
      ctx.font = `600 ${size}px system-ui, sans-serif`;
      ctx.textAlign = 'left';
      ctx.textBaseline = 'alphabetic';
      ctx.lineWidth = Math.max(2, size / 6);
      ctx.strokeStyle = halo;
      text.split('\n').forEach((line, i) => {
        const y = s[0][1] + i * size * 1.25;
        ctx.strokeText(line, s[0][0], y);
        ctx.fillText(line, s[0][0], y);
      });
      break;
    }
  }
  ctx.lineCap = 'butt';
  ctx.lineJoin = 'miter';
}

/** Dolu ok ucu: <paramref name="to"/> noktasında, <paramref name="from"/> yönünden gelen. */
function arrowHead(
  ctx: CanvasRenderingContext2D,
  from: [number, number],
  to: [number, number],
  size: number,
) {
  const angle = Math.atan2(to[1] - from[1], to[0] - from[0]);
  ctx.beginPath();
  ctx.moveTo(to[0], to[1]);
  ctx.lineTo(to[0] - size * Math.cos(angle - 0.4), to[1] - size * Math.sin(angle - 0.4));
  ctx.lineTo(to[0] - size * Math.cos(angle + 0.4), to[1] - size * Math.sin(angle + 0.4));
  ctx.closePath();
  ctx.fill();
}

/**
 * Revizyon bulutu: dikdörtgenin kenarları boyunca dışa bombeli yaylar. Yay boyu dikdörtgenin kısa kenarının beşte biri
 * (çizimle ölçeklenir); kenarlar ekranda saat yönünde dolaşılır, her yay saat yönünde çizilince dışa bombelenir.
 */
function cloud(ctx: CanvasRenderingContext2D, a: [number, number], b: [number, number]) {
  const [x1, y1, x2, y2] = [
    Math.min(a[0], b[0]),
    Math.min(a[1], b[1]),
    Math.max(a[0], b[0]),
    Math.max(a[1], b[1]),
  ];
  const w = x2 - x1,
    h = y2 - y1;
  const chord = Math.max(Math.min(w, h) / 5, Math.max(w, h) / 40, 3);
  const corners: [number, number][] = [
    [x1, y1],
    [x2, y1],
    [x2, y2],
    [x1, y2],
  ];
  ctx.beginPath();
  ctx.moveTo(x1, y1);
  for (let c = 0; c < 4; c++) {
    const [p, q] = [corners[c], corners[(c + 1) % 4]];
    const side = Math.hypot(q[0] - p[0], q[1] - p[1]);
    const n = Math.max(1, Math.round(side / chord));
    const dx = (q[0] - p[0]) / n,
      dy = (q[1] - p[1]) / n;
    const forward = Math.atan2(dy, dx);
    for (let i = 0; i < n; i++) {
      const mx = p[0] + dx * (i + 0.5),
        my = p[1] + dy * (i + 0.5);
      ctx.arc(mx, my, Math.hypot(dx, dy) / 2, forward + Math.PI, forward + 2 * Math.PI, false);
    }
  }
  ctx.stroke();
}

/** Ölçü: iki uç arasında çizgi, uçlarda eğik işaretler ve ortada, çizgiye paralel okunur yönde uzunluk. */
function dimension(
  ctx: CanvasRenderingContext2D,
  a: [number, number],
  b: [number, number],
  label: string,
  halo: string,
) {
  const angle = Math.atan2(b[1] - a[1], b[0] - a[0]);
  ctx.beginPath();
  ctx.moveTo(a[0], a[1]);
  ctx.lineTo(b[0], b[1]);
  for (const [x, y] of [a, b]) {
    // Mimari ölçü işareti: çizgiye 45° eğik kısa çizgi.
    ctx.moveTo(x - 6 * Math.cos(angle + Math.PI / 4), y - 6 * Math.sin(angle + Math.PI / 4));
    ctx.lineTo(x + 6 * Math.cos(angle + Math.PI / 4), y + 6 * Math.sin(angle + Math.PI / 4));
  }
  ctx.stroke();
  // Yazı ters dönmesin: açı (-90°, 90°] aralığına getirilir.
  const readable =
    angle > Math.PI / 2 ? angle - Math.PI : angle <= -Math.PI / 2 ? angle + Math.PI : angle;
  ctx.save();
  ctx.translate((a[0] + b[0]) / 2, (a[1] + b[1]) / 2);
  ctx.rotate(readable);
  ctx.font = '600 12px system-ui, sans-serif';
  ctx.textAlign = 'center';
  ctx.textBaseline = 'bottom';
  ctx.lineWidth = 3;
  ctx.strokeStyle = halo;
  ctx.strokeText(label, 0, -4);
  ctx.fillText(label, 0, -4);
  ctx.restore();
}
