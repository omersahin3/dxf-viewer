import { DxfBox, DxfEntity, DxfLinetypeShape } from '../../core/models';
import { DrawOrder, ORDER_AREA, ORDER_LINE, ORDER_TEXT, OrderKind } from './draw-order';
import { boxes } from './geometry';
import {
  MAX_HATCH_LINES,
  MIN_GRADIENT_PX,
  MIN_HATCH_SPACING_PX,
  drawGradient,
  drawPattern,
  gradientColors,
  mixColors,
  patternAxes,
  patternSteps,
  ringPath,
} from './hatch';
import {
  ComplexPattern,
  LinetypeLabel,
  Linetypes,
  MAX_LINETYPE_SHAPES,
  MIN_PATTERN_PX,
  PathPoint,
  TAU,
  complexPattern,
  dashArray,
  placeOnArc,
  placeOnPolyline,
} from './linetypes';
import {
  LINE_SPACING,
  drawRun,
  drawTextBlock,
  fontAt,
  laidOut,
  shxFace,
  textFont,
  textLayout,
  textLines,
  textWidth,
  writeText,
} from './text';
import { Point } from './types';

/**
 * Toplu çizimin bir katmanı: dolgular (anahtar: renk|opaklık|kural), çizgileriyle çizilen desenli taramalar (varlık
 * sırası, görünen kutusu, çizgi kalınlığı, opaklık), çizgiler (anahtar: renk|kalınlık|kesik|birleşim|opaklık) ve
 * üstte yazılar ile noktalar (varlık sıraları).
 */
export interface DrawGroup {
  fills: Map<string, Path2D>;
  /** Degrade taramalar (varlık sıraları): her biri kendi degradesiyle ayrı doldurulur. */
  gradients: number[];
  paths: Map<string, Path2D>;
  onTop: number[];
  patterns: { i: number; box: number[]; width: number; alpha: number }[];
  /** Karmaşık çizgi tiplerinin yazıları. */
  labels: LinetypeLabel[];
}

/** Toplu çizimin karşılaştırma katmanındaki seçenekleri (bkz. drawDiff). */
export interface BatchOptions {
  /** Yalnızca dolgular (HATCH, SOLID) ya da yalnızca geri kalanlar (çizgiler, yazılar, noktalar). */
  part?: 'fills' | 'lines';
  /** Çizgi tipinin yerine bu kesik desen (ekran pikseli, virgülle ayrılmış). */
  dash?: string;
  /** Okunamayacak kadar küçük (4 pikselden küçük) yazıların yeri boyanır. */
  smallText?: boolean;
}

/**
 * Değişen genişlikli çoklu çizginin dolu bantları, ekran koordinatında (`k` piksel / çizim birimi): genişliği
 * kesintisiz süren kenarlar tek çokgen olur ve ara köşelerde AutoCAD'deki gibi sivri birleşir (yaylarda ve köşelerde
 * boşluk kalmaz). Ekranda bir pikselden ince kenarlar `thin` yoluna ince çizgi olarak eklenir.
 */
export function addBands(
  band: Path2D,
  thin: Path2D,
  s: [number, number][],
  widths: number[],
  k: number,
) {
  let left: [number, number][] = [],
    right: [number, number][] = [];
  const close = () => {
    if (left.length > 1) {
      band.moveTo(...left[0]);
      for (let i = 1; i < left.length; i++) band.lineTo(...left[i]);
      for (let i = right.length - 1; i >= 0; i--) band.lineTo(...right[i]);
      band.closePath();
    }
    left = [];
    right = [];
  };
  let previous: [number, number] | null = null;
  for (let e = 0; e < widths.length / 2; e++) {
    const [ax, ay] = s[e],
      [bx, by] = s[(e + 1) % s.length];
    const start = (widths[2 * e] * k) / 2,
      end = (widths[2 * e + 1] * k) / 2,
      length = Math.hypot(bx - ax, by - ay);
    if (!length || Math.max(start, end) < 0.5) {
      close();
      previous = null;
      if (length) {
        thin.moveTo(ax, ay);
        thin.lineTo(bx, by);
      }
      continue;
    }
    const n: [number, number] = [(ay - by) / length, (bx - ax) / length];
    const turn = previous ? 1 + previous[0] * n[0] + previous[1] * n[1] : 0;
    if (previous && widths[2 * e - 1] === widths[2 * e] && turn > 0.2) {
      // Sivri birleşim: iki normalin açıortayı, köşede genişliği koruyacak kadar uzatılır (çok keskin dönüşte kesilir).
      const mx = (previous[0] + n[0]) / turn,
        my = (previous[1] + n[1]) / turn;
      left[left.length - 1] = [ax + mx * start, ay + my * start];
      right[right.length - 1] = [ax - mx * start, ay - my * start];
    } else {
      close();
      left.push([ax + n[0] * start, ay + n[1] * start]);
      right.push([ax - n[0] * start, ay - n[1] * start]);
    }
    left.push([bx + n[0] * end, by + n[1] * end]);
    right.push([bx - n[0] * end, by - n[1] * end]);
    previous = n;
  }
  close();
}

/**
 * Çizimin görünümü: dünya koordinatındaki merkez, ölçek (piksel / birim), tuval boyutu (CSS pikseli), çizgi tipleri,
 * kesik desenlerin ölçek çarpanı (düzen penceresinde) ve varlık listelerinin sınır kutusu önbelleği.
 */
export interface RenderView {
  center: Point;
  scale: number;
  width: number;
  height: number;
  linetypes: Linetypes;
  linetypeFactor: number;
  boxCache: WeakMap<DxfEntity[], Float64Array>;
}

/**
 * Varlıkları renk/kalınlık gruplarına ayırıp her grubu tek yolda çizer; ekran dışında kalan ve yarım pikselden
 * küçük varlıklar atlanır. Yüz binlerce varlıkta da kaydırma akıcı kalır. Çizim sırası korunur: varlıklar sıralı
 * katmanlara yerleşir (DrawOrder; sonra gelen dolgu altındaki çizgi ve yazıları örter), bir katmanda önce dolgular
 * (HATCH, SOLID), sonra çizgiler, en üstte yazılar ve noktalar çizilir. Örtüler (WIPEOUT) `mask` rengiyle
 * doldurulur ve grupları böler: örtüden önce gelenler çizilip örtülür, sonrakiler üstüne çizilir. Örtü rengi
 * verilmezse (karşılaştırma katmanı) örtünün yalnızca sınırı çizilir. Yazı bölümlerinin kendi renkleri `spanColor`
 * ile çizilir; verilmezse (karşılaştırma katmanı) bölümler de varlığın rengini alır. Karşılaştırma katmanının
 * seçenekleri `options`tadır (yalnızca dolgular ya da çizgiler, kesik desen, küçük yazıların yeri).
 */
export function drawBatched(
  view: RenderView,
  ctx: CanvasRenderingContext2D,
  entities: DxfEntity[],
  hidden: Set<string>,
  g: DxfBox,
  color: (v: DxfEntity) => string,
  lineWidth: (v: DxfEntity) => number,
  mask?: string,
  spanColor?: (color: number, v: DxfEntity) => string,
  opacity: (v: DxfEntity) => number = () => 1,
  options: BatchOptions = {},
) {
  let k = view.boxCache.get(entities);
  if (!k) view.boxCache.set(entities, (k = boxes(entities)));
  const o = view.scale,
    mx = view.center.x,
    my = view.center.y,
    w2 = view.width / 2,
    h2 = view.height / 2;
  const halfPixel = 0.5 / o;
  // Çizim sırası: nesneler sıralı katmanlara yerleşir, her katman toplu çizilir (bkz. DrawOrder). Dolguların
  // anahtarları (renk, opaklık, dolgu kuralı) sayıya çevrilir: aynı anahtarlı dolgular aynı katmanda birleşebilir.
  const groups: DrawGroup[] = [];
  const order = new DrawOrder(view.width, view.height);
  const fillIds = new Map<string, number>();
  const place = (j: number, kind: OrderKind, fill?: string) => {
    let id = 0;
    if (fill !== undefined) {
      id = fillIds.get(fill) ?? fillIds.size;
      fillIds.set(fill, id);
    }
    const level = order.place(
      (k[j] - mx) * o + w2,
      h2 - (k[j + 3] - my) * o,
      (k[j + 2] - mx) * o + w2,
      h2 - (k[j + 1] - my) * o,
      kind,
      id,
    );
    while (groups.length <= level)
      groups.push({
        fills: new Map(),
        gradients: [],
        paths: new Map(),
        onTop: [],
        patterns: [],
        labels: [],
      });
    return groups[level];
  };
  const pathOf = (paths: Map<string, Path2D>, key: string) => {
    let path = paths.get(key);
    if (!path) paths.set(key, (path = new Path2D()));
    return path;
  };
  let masks: Path2D | null = null;
  // Kesikli çizgi: nesnenin ya da katmanının çizgi tipi deseni, ölçeklerle ekran pikseline çevrilir. Deseninden
  // kısa nesne ve ekranda çok sık desen düz çizilir (AutoCAD'de de öyle görünür). Karmaşık çizgi tipinin şekil ve
  // yazıları desen görünürken boşluklarına yerleşir.
  const lt = view.linetypes;
  const dashes = new Map<string, { dash: string; complex: ComplexPattern | null }>();
  const linetypeOf = (v: DxfEntity, j: number) => {
    const name = v.linetype ?? lt.layers.get(v.layer);
    const p = name ? lt.patterns.get(name.toLowerCase()) : undefined;
    if (!name || !p) return null;
    const scale = (v.linetypeScale ?? 1) * lt.scale * view.linetypeFactor;
    const extent =
      Math.max(k[j + 2] - k[j], k[j + 3] - k[j + 1]) * (v.type === 'CIRCLE' ? Math.PI : 1);
    if (p.length * scale * o < MIN_PATTERN_PX || extent < p.length * scale) return null;
    const id = `${name}|${scale}`;
    let style = dashes.get(id);
    if (!style) {
      const shapes = lt.shapes.get(name.toLowerCase());
      const dash = dashArray(p.pattern, scale * o)
        .map((x) => x.toFixed(2))
        .join(',');
      dashes.set(
        id,
        (style = {
          dash,
          complex: shapes?.length ? complexPattern(p.pattern, shapes, scale * o) : null,
        }),
      );
    }
    return style;
  };
  let shapeCount = 0;
  // Şekiller çizginin renginde ve kalınlığında, kesiksiz çizilir; yazılar katmanın yazılarıyla.
  const addShapes = (
    v: DxfEntity,
    c: ComplexPattern,
    group: DrawGroup,
    alpha: number,
    sx: number,
    sy: number,
  ) => {
    if (shapeCount >= MAX_LINETYPE_SHAPES) return;
    const rect = [-c.margin, -c.margin, view.width + c.margin, view.height + c.margin];
    const fill = color(v);
    const path = pathOf(group.paths, `${fill}|${lineWidth(v)}|||${alpha}`);
    const f = c.f;
    const emit = (s: DxfLinetypeShape, [x, y, ux, uy]: PathPoint) => {
      if (++shapeCount > MAX_LINETYPE_SHAPES) return false;
      // Y kaydırması çizginin soluna: ekranda yön (ux, uy) iken sol (uy, -ux).
      const ox = x + uy * (s.y ?? 0) * f,
        oy = y - ux * (s.y ?? 0) * f;
      const angle = (s.absolute ? 0 : Math.atan2(-uy, ux)) + ((s.rotation ?? 0) * Math.PI) / 180;
      const cos = Math.cos(angle) * f,
        sin = Math.sin(angle) * f;
      for (const st of s.strokes ?? []) {
        path.moveTo(ox + st[0] * cos - st[1] * sin, oy - st[0] * sin - st[1] * cos);
        for (let t = 2; t + 1 < st.length; t += 2)
          path.lineTo(ox + st[t] * cos - st[t + 1] * sin, oy - st[t] * sin - st[t + 1] * cos);
      }
      const px = (s.height ?? 0) * f;
      if (s.text && px >= 4)
        group.labels.push({
          text: s.text,
          x: ox,
          y: oy,
          angle,
          px,
          widthFactor: s.widthFactor ?? 1,
          font: s.font,
          color: fill,
          alpha,
        });
      return true;
    };
    const n = v.points;
    if (v.type === 'CIRCLE' || v.type === 'ARC') {
      if (!v.radius) return;
      const a1 = v.type === 'CIRCLE' ? 0 : (-(v.startAngle ?? 0) * Math.PI) / 180;
      const a2 = v.type === 'CIRCLE' ? -TAU : (-(v.endAngle ?? 360) * Math.PI) / 180;
      const sweep = v.type === 'CIRCLE' ? TAU : (((a1 - a2) % TAU) + TAU) % TAU;
      placeOnArc(c, sx, sy, v.radius * o, a1, sweep, rect, emit);
      return;
    }
    const pts: number[] = [];
    for (const [x, y] of n) pts.push((x - mx) * o + w2, h2 - (y - my) * o);
    if (v.isClosed && n.length > 2) pts.push(pts[0], pts[1]);
    placeOnPolyline(c, pts, rect, emit);
  };

  const flush = () => {
    for (const group of groups)
      drawGroup(view, ctx, entities, group, color, opacity, spanColor, options);
    groups.length = 0;
    order.reset();
  };
  // Örtü, soluk çizilen karşılaştırma görünümünde de altını tümüyle kapatır.
  const flushMasks = () => {
    if (!masks) return;
    const alpha = ctx.globalAlpha;
    ctx.globalAlpha = 1;
    ctx.fillStyle = mask!;
    ctx.fill(masks);
    ctx.globalAlpha = alpha;
    masks = null;
  };

  for (let i = 0; i < entities.length; i++) {
    const v = entities[i];
    const j = i * 4;
    if (
      k[j] > g.maxX ||
      k[j + 2] < g.minX ||
      k[j + 1] > g.maxY ||
      k[j + 3] < g.minY ||
      hidden.has(v.layer)
    )
      continue;
    if (options.part && (v.type === 'HATCH' || v.type === 'SOLID') !== (options.part === 'fills'))
      continue;
    const n = v.points;
    if (!n.length) continue;
    if (v.type === 'WIPEOUT' && mask) {
      if (k[j + 2] - k[j] < halfPixel && k[j + 3] - k[j + 1] < halfPixel) continue;
      flush();
      masks ??= new Path2D();
      masks.moveTo((n[0][0] - mx) * o + w2, h2 - (n[0][1] - my) * o);
      for (let t = 1; t < n.length; t++)
        masks.lineTo((n[t][0] - mx) * o + w2, h2 - (n[t][1] - my) * o);
      masks.closePath();
      continue;
    }
    flushMasks();
    if (v.type === 'TEXT' || v.type === 'MTEXT' || v.type === 'POINT') {
      place(j, ORDER_TEXT).onTop.push(i);
      continue;
    }
    if (k[j + 2] - k[j] < halfPixel && k[j + 3] - k[j + 1] < halfPixel) continue;
    const sx = (n[0][0] - mx) * o + w2,
      sy = h2 - (n[0][1] - my) * o;
    // Saydam nesneler aynı opaklıktakilerle birlikte çizilir (anahtarın son öğesi).
    const alpha = opacity(v);

    if (v.type === 'HATCH' && v.pattern !== 'SOLID' && v.patternLines?.length) {
      // Desenli tarama çizgileriyle çizilir; desen ekranda çok sıksa (ya da çok fazla çizgi gerekiyorsa) aşağıda
      // yarı saydam doldurulur. AutoCAD'de de uzaktan sık taramalar dolu görünür.
      const box = [
        Math.max(k[j], g.minX),
        Math.max(k[j + 1], g.minY),
        Math.min(k[j + 2], g.maxX),
        Math.min(k[j + 3], g.maxY),
      ];
      let count = 0;
      for (const line of v.patternLines) {
        if (Math.abs(patternAxes(line).spacing) * o < MIN_HATCH_SPACING_PX) {
          count = Infinity;
          break;
        }
        const [first, last] = patternSteps(line, box);
        count += Math.max(0, last - first + 1);
      }
      if (count <= MAX_HATCH_LINES) {
        place(j, ORDER_LINE).patterns.push({ i, box, width: lineWidth(v), alpha });
        continue;
      }
    }
    // Degrade her taramada ayrı çerçevededir: başka dolguyla birleşmez (kendine özgü anahtar). Ekranda birkaç
    // pikselden küçük degrade, iki renginin ortasında düz dolgu olarak öteki dolgularla birlikte çizilir.
    const gradient = v.type === 'HATCH' && v.gradient && spanColor ? v.gradient : null;
    const small =
      gradient &&
      (k[j + 2] - k[j]) * o < MIN_GRADIENT_PX &&
      (k[j + 3] - k[j + 1]) * o < MIN_GRADIENT_PX;
    if (gradient && !small) {
      place(j, ORDER_AREA, `#${i}`).gradients.push(i);
      continue;
    }
    if (v.type === 'HATCH' || v.type === 'SOLID') {
      // Tam dolgu opak; çizgileriyle çizilemeyen desenli tarama yarı saydam. Halkalar çift-tek kuralıyla
      // doldurulduğu için iç halkalar (adalar) boş kalır.
      const fill = gradient
        ? mixColors(...gradientColors(gradient, (c) => spanColor!(c, v)), 0.5)
        : color(v);
      const key = `${fill}|${(v.pattern === 'SOLID' ? 1 : 0.25) * alpha}`;
      const path = pathOf(place(j, ORDER_AREA, key).fills, key);
      const rings = v.rings?.length ? v.rings : [0];
      rings.forEach((start, h) => {
        const end = rings[h + 1] ?? n.length;
        path.moveTo((n[start][0] - mx) * o + w2, h2 - (n[start][1] - my) * o);
        for (let t = start + 1; t < end; t++)
          path.lineTo((n[t][0] - mx) * o + w2, h2 - (n[t][1] - my) * o);
        path.closePath();
      });
      continue;
    }

    // Değişen genişlikli çoklu çizgi (ok uçları gibi) dolu bantlarla çizilir.
    const widths = v.widths;
    if (widths && widths.length > 1 && n.length > 1) {
      const fillKey = `${color(v)}|${alpha}|nonzero`;
      const group = place(j, ORDER_AREA, fillKey);
      const band = pathOf(group.fills, fillKey);
      const thin = pathOf(group.paths, `${color(v)}|${lineWidth(v)}|||${alpha}`);
      addBands(
        band,
        thin,
        n.map(([x, y]) => [(x - mx) * o + w2, h2 - (y - my) * o]),
        widths,
        o,
      );
      continue;
    }
    // Sabit genişlikli çoklu çizgi, genişliği (çizimle ölçeklenir) kalınlığında ve AutoCAD'deki gibi sivri köşeli çizilir.
    const wide = widths?.length === 1 ? Math.round(widths[0] * o * 100) / 100 : 0;
    const style = options.dash ? null : linetypeOf(v, j);
    const dash = options.dash ?? style?.dash ?? '';
    const key =
      wide > lineWidth(v)
        ? `${color(v)}|${wide}|${dash}|miter|${alpha}`
        : `${color(v)}|${lineWidth(v)}|${dash}||${alpha}`;
    const lineGroup = place(j, ORDER_LINE);
    const path = pathOf(lineGroup.paths, key);
    if (style?.complex) addShapes(v, style.complex, lineGroup, alpha, sx, sy);
    switch (v.type) {
      case 'LINE':
      case 'LWPOLYLINE':
      case 'POLYLINE':
      case 'ELLIPSE':
      case 'SPLINE':
      case 'LEADER':
      case 'WIPEOUT':
        if (n.length < 2) break;
        path.moveTo(sx, sy);
        for (let t = 1; t < n.length; t++)
          path.lineTo((n[t][0] - mx) * o + w2, h2 - (n[t][1] - my) * o);
        // Kapatılan yol başlangıç köşesinde de birleşir (kalın çizgide çentik kalmaz).
        if (v.isClosed) path.closePath();
        break;
      case 'CIRCLE':
      case 'ARC': {
        if (!v.radius) break;
        const r = v.radius * o;
        // Y ekseni ters çevrildiği için saat yönünün tersi açılar ekranda eksi yönde çizilir.
        const a1 = v.type === 'CIRCLE' ? 0 : (-(v.startAngle ?? 0) * Math.PI) / 180;
        const a2 = v.type === 'CIRCLE' ? -2 * Math.PI : (-(v.endAngle ?? 360) * Math.PI) / 180;
        path.moveTo(sx + r * Math.cos(a1), sy + r * Math.sin(a1));
        path.arc(sx, sy, r, a1, a2, true);
        break;
      }
    }
  }
  flushMasks();
  flush();
}

/** Bir katmanın dolguları, desenli taramaları, çizgileri ve üstte yazılar ile noktalar. */
function drawGroup(
  view: RenderView,
  ctx: CanvasRenderingContext2D,
  entities: DxfEntity[],
  { fills, gradients, paths, onTop, patterns, labels }: DrawGroup,
  color: (v: DxfEntity) => string,
  opacity: (v: DxfEntity) => number,
  spanColor?: (color: number, v: DxfEntity) => string,
  options: BatchOptions = {},
) {
  const o = view.scale,
    mx = view.center.x,
    my = view.center.y,
    w2 = view.width / 2,
    h2 = view.height / 2;
  const baseAlpha = ctx.globalAlpha;
  // Taramalar çift-tek kuralıyla (adalar boş kalır), geniş çoklu çizgi bantları birleşerek doldurulur.
  for (const [key, path] of fills) {
    const [r, alpha, rule] = key.split('|');
    ctx.fillStyle = r;
    ctx.globalAlpha = baseAlpha * Number(alpha);
    ctx.fill(path, rule === 'nonzero' ? 'nonzero' : 'evenodd');
  }
  // Degradeler; tek renkle çizilen katmanda (disiplin, karşılaştırma) varlığın renginde düz dolgu.
  for (const i of gradients) {
    const v = entities[i],
      g = v.gradient!;
    ctx.globalAlpha = baseAlpha * opacity(v);
    if (!spanColor) {
      ctx.fillStyle = color(v);
      ctx.fill(ringPath(v, { o, mx, my, w2, h2 }), 'evenodd');
      continue;
    }
    const [c1, c2] = gradientColors(g, (c) => spanColor(c, v));
    drawGradient(ctx, v, c1, c2, { o, mx, my, w2, h2 });
  }
  for (const p of patterns) {
    ctx.globalAlpha = baseAlpha * p.alpha;
    ctx.strokeStyle = color(entities[p.i]);
    ctx.lineWidth = p.width;
    drawPattern(ctx, entities[p.i], p.box, { o, mx, my, w2, h2 });
  }
  for (const [key, path] of paths) {
    const [r, lineW, dash, join, alpha] = key.split('|');
    ctx.globalAlpha = baseAlpha * Number(alpha);
    ctx.strokeStyle = r;
    ctx.lineWidth = Number(lineW);
    // Kalın çizgilerin sivri köşeleri taşmasın; geniş çoklu çizgiler AutoCAD'deki gibi sivri köşelidir.
    ctx.lineJoin = join === 'miter' || ctx.lineWidth <= 1.5 ? 'miter' : 'round';
    ctx.setLineDash(dash ? dash.split(',').map(Number) : []);
    ctx.stroke(path);
  }
  ctx.setLineDash([]);
  ctx.lineJoin = 'miter';

  ctx.textAlign = 'left';
  ctx.textBaseline = 'alphabetic';
  for (const l of labels) {
    ctx.globalAlpha = baseAlpha * l.alpha;
    ctx.fillStyle = l.color;
    ctx.save();
    ctx.translate(l.x, l.y);
    ctx.rotate(-l.angle);
    if (l.widthFactor !== 1) ctx.scale(l.widthFactor, 1);
    writeText(ctx, l.text, 0, 0, l.px, { font: l.font });
    ctx.restore();
  }
  for (const i of onTop) {
    const v = entities[i];
    const sx = (v.points[0][0] - mx) * o + w2,
      sy = h2 - (v.points[0][1] - my) * o;
    ctx.globalAlpha = baseAlpha * opacity(v);
    if (v.type === 'POINT') {
      ctx.fillStyle = color(v);
      ctx.fillRect(sx - 1.5, sy - 1.5, 3, 3);
      continue;
    }
    const sizePx = (v.height ?? 1) * o;
    if (!v.text) continue;
    if (sizePx < 4) {
      if (options.smallText) drawTextBlock(ctx, v, sx, sy, o, color(v), options.dash);
      continue;
    }
    // Satır aralığı ve bağlantı noktası büyük harf yüksekliğiyle hesaplanır.
    const capPx = Math.min(sizePx, 200);
    const fill = color(v);
    // MTEXT bağlantı noktası: son satırın taban çizgisi blok yüksekliğine göre aşağı kaydırılır, önceki satırlar
    // satır aralığıyla yukarı dizilir. Yerleştirilmemiş yazının yatay hizasını tuval yapar.
    const a = v.attachment ?? 0;
    const row = a ? 2 - Math.floor((a - 1) / 3) : 0;
    // Y ekseni ters olduğundan saat yönünün tersindeki açı ekranda eksi yönde döner.
    ctx.save();
    ctx.translate(sx, sy);
    if (v.angle) ctx.rotate((-v.angle * Math.PI) / 180);
    if (laidOut(v)) {
      // Yerleştirilen yazı: parçalar kendi biçimleriyle yerleşimdeki konumlarına yazılır (k: piksel / çizim birimi).
      // Ters yazı yazı ekseninde aynalanır; genişlik çarpanını her parça kendisi uygular.
      const layout = textLayout(v);
      const k = capPx / (v.height || 1);
      const block = layout.height * k;
      const top = (block * row) / 2 - block;
      if (v.backward) ctx.scale(-1, 1);
      for (const line of layout.lines) {
        const y = top + line.y * k;
        for (const r of line.runs)
          drawRun(
            ctx,
            r,
            r.x * k,
            y - r.rise * k,
            k,
            r.span.color != null && spanColor ? spanColor(r.span.color, v) : fill,
          );
      }
    } else {
      ctx.fillStyle = fill;
      const lines = textLines(v);
      const step = capPx * LINE_SPACING;
      const last = (row * (capPx + (lines.length - 1) * step)) / 2;
      // Genişlik çarpanı harfleri yazı yönünde daraltır; ters yazı yazı ekseninde aynalanır. Hizalama noktası sabit kalır.
      if (v.widthFactor || v.backward) ctx.scale((v.widthFactor || 1) * (v.backward ? -1 : 1), 1);
      const lineY = (i: number) => last - (lines.length - 1 - i) * step;
      if (shxFace(v.font)) {
        // SHX çizgileri tuvalin hizasını bilmez: satır, genişliğinin hizaya düşen payı kadar sola kayar.
        const share = a ? ((a - 1) % 3) / 2 : 0;
        lines.forEach((line, i) =>
          writeText(ctx, line, -textWidth(line, v) * capPx * share, lineY(i), capPx, v),
        );
      } else {
        ctx.font = fontAt(textFont(v), capPx);
        ctx.textAlign = a ? (['left', 'center', 'right'] as const)[(a - 1) % 3] : 'left';
        lines.forEach((line, i) => ctx.fillText(line, 0, lineY(i)));
      }
    }
    ctx.restore();
  }
  ctx.globalAlpha = baseAlpha;
}
