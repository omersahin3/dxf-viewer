import { HttpErrorResponse } from '@angular/common/http';
import {
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  input,
  OnInit,
  signal,
  viewChild,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { Router, RouterLink } from '@angular/router';
import { Api, download } from '../core/api';
import { LocalNumberPipe, LocalDatePipe, sheetKey } from '../core/format';
import { MessageService } from '../core/messages';
import {
  DxfRegion,
  DxfBox,
  DxfEntity,
  DxfData,
  DxfComparison,
  DxfFonts,
  DxfGradient,
  DxfHatchLine,
  DxfLinetypeShape,
  DxfLayoutData,
  DxfPick,
  DxfTextSpan,
  DxfViewport,
  DxfViewResponse,
  Markup,
  MarkupKind,
  ProjectFile,
} from '../core/models';
import { errorMessage } from '../core/http';
import {
  drawMarkupShape,
  geometryBounds,
  MARKUP_COLORS,
  MARKUP_ICONS,
  MARKUP_LABELS,
  MARKUP_TOOLS,
  markupGeometry,
  TWO_POINT_KINDS,
} from './markup-shapes';
import { findSnap, SNAP_KINDS, SNAP_LABELS, SnapKind, SnapPoint, SnapSource } from './snap';
import { DrawOrder, ORDER_AREA, ORDER_LINE, ORDER_TEXT, OrderKind } from './draw-order';

type Tool = 'pan' | 'measure' | 'area' | 'info' | 'markup';
type View = 'dxf' | 'pdf';
type ChangeKind = 'added' | 'deleted' | 'changed';
interface Point {
  x: number;
  y: number;
}

/**
 * Toplu çizimin bir katmanı: dolgular (anahtar: renk|opaklık|kural), çizgileriyle çizilen desenli taramalar (varlık
 * sırası, görünen kutusu, çizgi kalınlığı, opaklık), çizgiler (anahtar: renk|kalınlık|kesik|birleşim|opaklık) ve
 * üstte yazılar ile noktalar (varlık sıraları).
 */
interface DrawGroup {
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
interface BatchOptions {
  /** Yalnızca dolgular (HATCH, SOLID) ya da yalnızca geri kalanlar (çizgiler, yazılar, noktalar). */
  part?: 'fills' | 'lines';
  /** Çizgi tipinin yerine bu kesik desen (ekran pikseli, virgülle ayrılmış). */
  dash?: string;
  /** Okunamayacak kadar küçük (4 pikselden küçük) yazıların yeri boyanır. */
  smallText?: boolean;
}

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

/** MTEXT satır aralığı: taban çizgileri arasında yazı yüksekliğinin 5/3'ü (AutoCAD varsayılanı). */
const LINE_SPACING = 5 / 3;

/** Yazı tipi ölçümü için ayrı tuval; kaydırma yakınlaştırmadan bağımsız olduğundan 100 piksellik yazıyla ölçülür. */
const measure = document.createElement('canvas').getContext('2d')!;
let wrapped = new WeakMap<DxfEntity, string[]>();
const MEASURE_PX = 100;
const FONT = 'system-ui, sans-serif';

/**
 * DXF yazı tipi ailesi → tarayıcıdaki karşılığı ve yedekleri. AutoCAD ile gelen Bitstream yazı tipleri (Swis721) en
 * yakın Windows yazı tipine, Office yazı tipleri yoksa metrikleri aynı açık yazı tiplerine (Carlito, Liberation) düşer.
 * Listede olmayan aileler adıyla istenir; bilgisayarda yoksa varsayılana düşer.
 */
const FONT_FAMILIES: Record<string, string> = {
  arial: '"Arial", "Liberation Sans", Helvetica, sans-serif',
  'arial narrow': '"Arial Narrow", "Liberation Sans Narrow", "Arial", sans-serif',
  'times new roman': '"Times New Roman", "Liberation Serif", Times, serif',
  calibri: '"Calibri", Carlito, sans-serif',
  'century gothic': '"Century Gothic", "URW Gothic", sans-serif',
  'courier new': '"Courier New", "Liberation Mono", monospace',
  'segoe ui light': '"Segoe UI Light", "Segoe UI", system-ui, sans-serif',
  'ms pgothic': '"MS PGothic", "MS Gothic", sans-serif',
  'swis721 bt': '"Swis721 BT", "Arial", Helvetica, sans-serif',
  'swis721 cn bt': '"Swis721 Cn BT", "Arial Narrow", "Arial", sans-serif',
  'swis721 ltcn bt': '"Swis721 LtCn BT", "Arial Narrow", "Arial", sans-serif',
  // Sunucu yazım hatalarını bu adlara düzeltir (FontNames); tarayıcıda yoksa ölçüsü yakın yedekler.
  'arial black': '"Arial Black", "Arial", sans-serif',
  'calibri light': '"Calibri Light", "Calibri", Carlito, sans-serif',
  cambria: '"Cambria", Caladea, serif',
  consolas: '"Consolas", "Courier New", monospace',
  georgia: '"Georgia", "Times New Roman", serif',
  'segoe ui': '"Segoe UI", system-ui, sans-serif',
  tahoma: '"Tahoma", "DejaVu Sans", sans-serif',
  verdana: '"Verdana", "DejaVu Sans", sans-serif',
  isocpeur: '"ISOCPEUR", "Arial Narrow", sans-serif',
  isocteur: '"ISOCTEUR", "Arial Narrow", sans-serif',
  'microsoft jhenghei ui': '"Microsoft JhengHei UI", "Microsoft JhengHei", sans-serif',
};

interface TextFont {
  /** Tuval yazı tipinin boyuttan önceki kısmı (italik, kalın) ve sonraki kısmı (aile ve yedekleri). */
  prefix: string;
  family: string;
  /**
   * Büyük harf yüksekliğinin yazı boyutuna oranı (Arial'de ~0,72, Calibri'de ~0,64). DXF'teki yazı yüksekliği büyük
   * harf yüksekliğidir; tuvalin yazı boyutu bu oranla büyütülür, yoksa yazılar AutoCAD'dekinden küçük ve dar kalır.
   */
  cap: number;
}

const fonts = new Map<string, TextFont>();

/** Yazı tipini belirleyen alanlar: varlığın kendi biçimi ya da bir bölümünki. */
type FontChoice = Pick<DxfEntity, 'font' | 'bold' | 'italic'>;

/** Ölçüm tuvalinin yazı tipi; aynıysa yeniden atanmaz (atama, yazı tipi dizgisinin çözümlenmesi demektir). */
let measureFont = '';
function measureWith(font: string) {
  if (font !== measureFont) measure.font = measureFont = font;
}

/** Yazının tuval yazı tipi; aile ve biçim başına bir kez ölçülür (bilgisayarda olmayan aile yedeğiyle ölçülür). */
function textFont(v: FontChoice): TextFont {
  const key = `${v.italic ? 'i' : ''}${v.bold ? 'b' : ''}|${v.font ?? ''}`;
  let f = fonts.get(key);
  if (!f) {
    // Sunucudan gelmemiş SHX yazı tipi tarayıcıda da yoktur: varsayılanla yazılır.
    const family =
      v.font && !/\.shx$/i.test(v.font)
        ? (FONT_FAMILIES[v.font.toLowerCase()] ?? `"${v.font.replace(/"/g, '')}", ${FONT}`)
        : FONT;
    const prefix = `${v.italic ? 'italic ' : ''}${v.bold ? 'bold ' : ''}`;
    measureWith(`${prefix}${MEASURE_PX}px ${family}`);
    const ratio = measure.measureText('H').actualBoundingBoxAscent / MEASURE_PX;
    fonts.set(key, (f = { prefix, family, cap: ratio > 0.4 && ratio < 1 ? ratio : 0.7 }));
  }
  return f;
}

/** Büyük harf yüksekliği capPx piksel olan tuval yazı tipi. */
const fontAt = (f: TextFont, capPx: number) => `${f.prefix}${capPx / f.cap}px ${f.family}`;

/**
 * SHX yazı tipi (sunucudan, yalnızca çizimde yazılan harfleri): harf çizgileri büyük harf yüksekliği 1 olacak
 * ölçekte ve y aşağı; ilerleme aynı birimde. file: istenen sunucuda yoksa yerine çizilen yazı tipi.
 */
interface ShxFace {
  name: string;
  file?: string | null;
  glyphs: Map<string, { advance: number; strokes: Float32Array[] }>;
}

const shxFaces = new Map<string, ShxFace>();

/** SHX yazı tipinde olmayan karakterin ilerlemesi (büyük harf yüksekliğine oranı). */
const SHX_MISSING = 0.6;

/** Yazının SHX yazı tipi; sunucudan gelmemişse (ya da SHX değilse) boş: tuval yazı tipiyle yazılır. */
const shxFace = (font?: string | null) => (font ? shxFaces.get(font.toLowerCase()) : undefined);

/** Sunucudan gelen SHX harflerini ekler (başka çizimlerden gelenlerle birleşir). */
function addShxFonts(r: DxfFonts) {
  for (const [name, f] of Object.entries(r.fonts)) {
    const key = name.toLowerCase();
    let face = shxFaces.get(key);
    if (!face) shxFaces.set(key, (face = { name: key, file: f.file, glyphs: new Map() }));
    const k = 1 / (f.above || 1);
    for (const [ch, [advance, strokes]] of Object.entries(f.glyphs))
      face.glyphs.set(ch, {
        advance: advance * k,
        strokes: strokes.map((s) => Float32Array.from(s, (n, i) => (i % 2 ? -n : n) * k)),
      });
  }
  // Yazı genişlikleri yeni yazı tipiyle yeniden ölçülür.
  wrapped = new WeakMap();
  layouts = new WeakMap();
  shxPaths.clear();
}

/** Yazının çizgileri yazı tipi ve metin başına bir kez yol olur. */
const shxPaths = new Map<string, Path2D>();

function shxPath(face: ShxFace, text: string): Path2D {
  const key = `${face.name}\n${text}`;
  let p = shxPaths.get(key);
  if (p) return p;
  p = new Path2D();
  let x = 0;
  for (const ch of text) {
    const g = face.glyphs.get(ch);
    for (const s of g?.strokes ?? []) {
      p.moveTo(x + s[0], s[1]);
      for (let i = 2; i < s.length; i += 2) p.lineTo(x + s[i], s[i + 1]);
    }
    x += g ? g.advance : SHX_MISSING;
  }
  if (shxPaths.size >= 20000) shxPaths.clear();
  shxPaths.set(key, p);
  return p;
}

/** Bilgi panelindeki yazı tipi: SHX yazı tipi sunucuda yoksa yerine çizilen (yedek) ya da varsayılan. */
function fontLabel(font?: string | null): string {
  if (!font) return 'Varsayılan';
  const face = shxFace(font);
  if (!face) return /\.shx$/i.test(font) ? `${font} (sunucuda yok, varsayılanla çizildi)` : font;
  return face.file ? `${font} (sunucuda yok, yerine ${face.file})` : font;
}

/** Yazının genişliği, büyük harf yüksekliği 1 iken (genişlik çarpanı ve harf aralığı hariç). */
function textWidth(text: string, v: FontChoice): number {
  const face = shxFace(v.font);
  if (face) {
    let w = 0;
    for (const ch of text) w += face.glyphs.get(ch)?.advance ?? SHX_MISSING;
    return w;
  }
  measureWith(fontAt(textFont(v), MEASURE_PX));
  return measure.measureText(text).width / MEASURE_PX;
}

/**
 * Yazıyı taban çizgisinin sol ucu (x, y) olacak biçimde yazar; büyük harf yüksekliği capPx. SHX yazı tipinde harfler
 * 1 piksellik çizgilerdir (AutoCAD'deki gibi), rengi dolgu rengidir.
 */
function writeText(
  ctx: CanvasRenderingContext2D,
  text: string,
  x: number,
  y: number,
  capPx: number,
  v: FontChoice,
) {
  const face = shxFace(v.font);
  if (!face) {
    ctx.font = fontAt(textFont(v), capPx);
    ctx.fillText(text, x, y);
    return;
  }
  ctx.save();
  ctx.translate(x, y);
  ctx.scale(capPx, capPx);
  ctx.strokeStyle = ctx.fillStyle;
  ctx.lineWidth = 1 / capPx;
  ctx.lineCap = ctx.lineJoin = 'round';
  ctx.stroke(shxPath(face, text));
  ctx.restore();
}

/**
 * Yazının satırları: paragraflar (\n) ve kaydırma genişliği varsa o genişliğe sığmayan satırlar sözcük sınırından
 * bölünür (genişlik, yükseklik ve genişlik çarpanı oranıyla ölçülür). Varlık başına bir kez hesaplanır.
 */
function textLines(v: DxfEntity): string[] {
  let lines = wrapped.get(v);
  if (lines) return lines;
  const paragraphs = (v.text ?? '').split('\n');
  if (!v.width || !v.height) lines = paragraphs;
  else {
    // Sınır, büyük harf yüksekliği 1 iken.
    const limit = v.width / v.height / (v.widthFactor || 1);
    lines = [];
    for (const paragraph of paragraphs) {
      let line = '';
      for (const word of paragraph.split(' ')) {
        const candidate = line ? `${line} ${word}` : word;
        if (line && textWidth(candidate, v) > limit) {
          lines.push(line);
          line = word;
        } else line = candidate;
      }
      lines.push(line);
    }
  }
  wrapped.set(v, lines);
  return lines;
}

/** Yerleşmiş yazı parçası: sekmeler ve bölüm biçimleri satırı parçalara böler. Ölçüler çizim birimidir. */
interface TextRun {
  text: string;
  /** Yazı ekseninde bağlantı noktasından uzaklık ve parçanın genişliği (genişlik çarpanı dahil). */
  x: number;
  width: number;
  /** Taban çizgisinin satırın taban çizgisinden yukarı kayması (dikey hiza). */
  rise: number;
  span: DxfTextSpan;
  /** Yığılmış yazının üst ve alt kısmı. */
  stack?: [string, string];
}

/** Satır: parçaları ve taban çizgisinin yazı bloğunun üstünden uzaklığı. */
interface TextLine {
  runs: TextRun[];
  y: number;
}

/**
 * Yerleşmiş yazı: satırlar, yazı bloğunun genişliği ve yüksekliği (ilk satırın üstünden son satırın taban
 * çizgisine). Ölçüler çizim birimidir.
 */
interface TextLayout {
  lines: TextLine[];
  width: number;
  height: number;
}

let layouts = new WeakMap<DxfEntity, TextLayout>();

/** Paragraf hizası, girintisi, sekmesi ya da bölüm biçimi olan yazı yerleştirilerek çizilir. */
const laidOut = (v: DxfEntity) => !!(v.alignment || v.paragraphs || v.spans);

/** Yığılmış yazının kısımları yazı yüksekliğinin bu oranındadır. */
const STACK_SCALE = 0.6;

/** Metnin bölüm biçimindeki genişliği (çizim birimi; genişlik çarpanı ve harf aralığı dahil), yükseklik oranı scale. */
function spanWidth(text: string, s: DxfTextSpan, scale = 1): number {
  return textWidth(text, s) * s.height * scale * (s.widthFactor || 1) * (s.tracking || 1);
}

/** Yığının genişliği: kısımlar üst üste (en genişi) ya da eğik kesirde yan yana, aralarında tam boy eğik çizgi. */
function stackWidth([top, bottom]: [string, string], s: DxfTextSpan): number {
  const a = spanWidth(top, s, STACK_SCALE),
    b = spanWidth(bottom, s, STACK_SCALE);
  return s.stack === '#' ? a + spanWidth('/', s) + b : Math.max(a, b);
}

/**
 * Yazının satır yerleşimi; varlık başına bir kez hesaplanır. Parçalar kendi bölüm biçimleriyle (yükseklik, yazı tipi,
 * genişlik çarpanı) ölçülür. Her paragrafın ilk satırı sol girinti + ilk satır girintisinde, sonrakiler sol girintide
 * başlar; tanımlı genişlik varsa sağ girintiye sığmayan satır sözcük sınırından alta iner. Sekme sonraki durağa
 * gider: paragrafın durakları, asılı girintide (ilk satır solda başlıyorsa) sol girinti, sonra varsayılan aralığın
 * katları. Satırlar sütun kutusunda (tanımlı genişlik ya da en geniş satır) girintiler arasında sola, ortaya ya da
 * sağa dizilir; kutu bağlantı noktasının sütununa göre yerleşir: sol sütunda konumdan başlar, ortada konuma ortalanır,
 * sağda konumda biter. Satırın boyu en büyük parçasınınkidir (boş satırda satır sonunun bölümünün); taban çizgileri
 * arası alttaki satırın boyunun 5/3'üdür. Dikey hizası orta ya da üst olan küçük parçalar satırın ortasına ya da
 * üstüne kalkar.
 */
function textLayout(v: DxfEntity): TextLayout {
  let layout = layouts.get(v);
  if (layout) return layout;
  const text = v.text ?? '';
  const spans: DxfTextSpan[] = v.spans?.length
    ? v.spans
    : [
        {
          start: 0,
          height: v.height || 1,
          widthFactor: v.widthFactor,
          font: v.font,
          bold: v.bold,
          italic: v.italic,
        },
      ];
  // Bölümler başlangıçlarına göre sıralıdır: i. karakterin bölümü ve bir bölümün sonu.
  const spanAt = (i: number) => {
    let k = 0;
    while (k + 1 < spans.length && spans[k + 1].start <= i) k++;
    return k;
  };
  const spanEnd = (k: number) => (k + 1 < spans.length ? spans[k + 1].start : text.length);
  const column = v.width ?? 0;
  const anchor = 'lcr'[((v.attachment ?? 1) - 1) % 3];
  const placed: { runs: TextRun[]; end: number; right: number; align: string; height: number }[] =
    [];
  let a = 0;
  text.split('\n').forEach((paragraph, p) => {
    const b = a + paragraph.length;
    const format = v.paragraphs?.[p];
    const indent = format?.indent ?? 0,
      left = format?.left ?? 0,
      right = format?.right ?? 0;
    const align = v.alignment?.[p] ?? anchor;
    const stops = [...(format?.tabs ?? []), ...(indent < 0 ? [left] : [])].sort((x, y) => x - y);
    const tabSize = format?.tabSize || 4 * (v.height || 1);
    const nextStop = (x: number) =>
      stops.find((s) => s > x + 1e-9) ?? (Math.floor(x / tabSize + 1e-9) + 1) * tabSize;
    // [from, to) karakterlerini start'tan başlayarak yerleştirir.
    const place = (from: number, to: number, start: number) => {
      const runs: TextRun[] = [];
      let x = start;
      for (let k = spanAt(from), i = from; i < to && k < spans.length; k++) {
        const s = spans[k],
          end = Math.min(to, spanEnd(k));
        if (s.stack) {
          const whole = text.slice(s.start, spanEnd(k)),
            split = s.split ?? 0;
          const stack: [string, string] = [
            whole.slice(0, split),
            whole.slice(split + (split > 0 && split < whole.length ? 1 : 0)),
          ];
          const width = stackWidth(stack, s);
          runs.push({ text: '', x, width, rise: 0, span: s, stack });
          x += width;
        } else
          text
            .slice(i, end)
            .split('\t')
            .forEach((part, j) => {
              if (j > 0) x = nextStop(x);
              if (!part) return;
              const width = spanWidth(part, s);
              runs.push({ text: part, x, width, rise: 0, span: s });
              x += width;
            });
        i = end;
      }
      return { runs, end: x };
    };
    const limit = column > 0 ? column - right : Infinity;
    const finish = (from: number, to: number, start: number) => {
      // Ortalı ve sağa dayalı satırda sondaki boşluklar hizaya katılmaz.
      if (align !== 'l') while (to > from && text[to - 1] === ' ') to--;
      const { runs, end } = place(from, to, start);
      const height = runs.length
        ? Math.max(...runs.map((r) => r.span.height))
        : spans[spanAt(from)].height;
      for (const r of runs) r.rise = ((height - r.span.height) * (r.span.verticalAlign ?? 0)) / 2;
      placed.push({ runs, end, right, align, height });
    };
    // Satır sözcük sınırlarından (boşluklar) bölünür: last, satıra son sığan sözcüğün sonu.
    let from = a,
      start = left + indent,
      last = -1;
    for (let k = a; k <= b; k++) {
      if (k < b && text[k] !== ' ') continue;
      if (last > from && place(from, k, start).end > limit) {
        finish(from, last, start);
        from = last + 1;
        start = left;
      }
      last = k;
    }
    finish(from, b, start);
    a = b + 1;
  });
  const width = column > 0 ? column : Math.max(0, ...placed.map((l) => l.end + l.right));
  const box = (-width * 'lcr'.indexOf(anchor)) / 2;
  let y = 0;
  const lines = placed.map((l, i) => {
    y += i ? LINE_SPACING * l.height : l.height;
    const room = width - l.right - l.end;
    const shift = box + (l.align === 'c' ? room / 2 : l.align === 'r' ? room : 0);
    for (const r of l.runs) r.x += shift;
    return { runs: l.runs, y };
  });
  layouts.set(v, (layout = { lines, width, height: y }));
  return layout;
}

/**
 * Yerleşmiş parçayı çizer: (x, y) parçanın taban çizgisinin sol ucu (piksel, yazı ekseninde), k piksel / çizim
 * birimi. Genişlik çarpanı ve eğiklik parçanın kendi dönüşümüyle uygulanır; harf aralığı farklıysa harfler tek tek
 * yazılır. Alt çizgi taban çizgisinin altında, üst çizgi harflerin üstünde, üstü çizili çizgi ortadadır. Yığında
 * kısımlar küçük yazılır: kesirde çizginin üstünde ve altında ortalı, toleransta sola dayalı, eğik kesirde yan yana.
 */
function drawRun(
  ctx: CanvasRenderingContext2D,
  r: TextRun,
  x: number,
  y: number,
  k: number,
  fill: string,
) {
  const s = r.span;
  const wf = s.widthFactor || 1;
  const px = s.height * k; // büyük harf yüksekliği
  const line = Math.max(0.8, px * 0.06);
  const width = (r.width * k) / wf;
  ctx.save();
  ctx.translate(x, y);
  ctx.scale(wf, 1);
  if (s.oblique) ctx.transform(1, 0, -Math.tan((s.oblique * Math.PI) / 180), 1, 0, 0);
  ctx.fillStyle = fill;
  if (r.stack) {
    const [top, bottom] = r.stack;
    const small = px * STACK_SCALE;
    const a = textWidth(top, s) * small,
      b = textWidth(bottom, s) * small;
    if (s.stack === '#') {
      writeText(ctx, top, 0, -px * 0.45, small, s);
      writeText(ctx, '/', a, 0, px, s);
      writeText(ctx, bottom, a + textWidth('/', s) * px, px * 0.05, small, s);
    } else {
      const w = Math.max(a, b),
        centered = s.stack === '/';
      writeText(ctx, top, centered ? (w - a) / 2 : 0, -px * 0.58, small, s);
      writeText(ctx, bottom, centered ? (w - b) / 2 : 0, px * 0.18, small, s);
      if (centered) ctx.fillRect(0, -px * 0.5 - line / 2, w, line);
    }
  } else {
    const tracking = s.tracking || 1;
    if (tracking === 1) writeText(ctx, r.text, 0, 0, px, s);
    else {
      let cx = 0;
      for (const ch of r.text) {
        writeText(ctx, ch, cx, 0, px, s);
        cx += textWidth(ch, s) * px * tracking;
      }
    }
    if (s.underline) ctx.fillRect(0, px * 0.2, width, line);
    if (s.overline) ctx.fillRect(0, -px * 1.2 - line, width, line);
    if (s.strike) ctx.fillRect(0, -px * 0.5 - line / 2, width, line);
  }
  ctx.restore();
}

/** Çizimin çizgi tipleri: desenler (küçük harfli ada göre) ve boyları, katmanların çizgi tipleri, genel ölçek. */
interface Linetypes {
  patterns: Map<string, { pattern: number[]; length: number }>;
  /** Karmaşık çizgi tiplerinin şekil ve yazıları (küçük harfli ada göre). */
  shapes: Map<string, DxfLinetypeShape[]>;
  layers: Map<string, string>;
  scale: number;
}

/** Desen ekranda bundan kısaysa (piksel) çizgi düz çizilir: AutoCAD'de de çok sık desen düz görünür. */
const MIN_PATTERN_PX = 4;

/**
 * Çizgi kalınlığının (mm'nin yüzde biri) ekrandaki genişliği, CSS pikseli: AutoCAD'in model alanındaki gibi
 * yakınlaştırmayla değişmez ve 96 dpi ekrandaki gerçek boyutudur (0,25 mm ≈ 1 piksel). En incesi 1 pikseldir;
 * aynı genişlikteki çizgiler birlikte çizilebilsin diye çeyrek piksele yuvarlanır.
 */
function lineweightPixels(hundredths: number): number {
  return Math.max(1, Math.round((hundredths / 100) * (96 / 25.4) * 4) / 4);
}

/**
 * Çizgi tipi deseninin tuval kesik dizisi (piksel; k piksel / desen birimi): çizgi ve boşluklar sırayla, ilk öğe
 * çizgidir. Nokta (0) bir piksellik çizgidir; desen boşlukla başlıyorsa önüne boş bir çizgi konur, art arda gelen
 * aynı tür öğeler birleşir.
 */
function dashArray(pattern: number[], k: number): number[] {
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
interface ComplexPattern {
  period: number;
  ends: number[];
  shapes: DxfLinetypeShape[];
  f: number;
  margin: number;
}

/** Çizgi tipindeki yazı: sol alt köşesi (x, y) piksel, açı radyan (saat yönünün tersine), yükseklik piksel. */
interface LinetypeLabel {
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
const MAX_LINETYPE_SHAPES = 40000;

function complexPattern(pattern: number[], shapes: DxfLinetypeShape[], f: number): ComplexPattern {
  const ends: number[] = [];
  let at = 0;
  for (const e of pattern) ends.push((at += e === 0 ? 1 : Math.abs(e) * f));
  const margin = Math.max(...shapes.map((s) => (s.extent + Math.abs(s.y ?? 0)) * f)) + 2;
  return { period: at, ends, shapes, f, margin };
}

/** Şeklin yerleştiği nokta ve oradaki çizgi yönü (birim vektör), ekran pikseli. */
type PathPoint = [x: number, y: number, ux: number, uy: number];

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
function placeOnPolyline(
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

const TAU = 2 * Math.PI;

/**
 * Şekilleri yay boyunca yerleştirir: merkez (cx, cy), yarıçap r (piksel), başlangıç açısı a1 ve açıların azaldığı
 * yönde sweep kadar (ekranda; tuvaldeki gibi). Yalnızca dikdörtgende görünebilecek açı aralığında: merkez dışarıdaysa
 * dikdörtgen merkezden π'den dar bir açıyla görünür.
 */
function placeOnArc(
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

/** Desen iki çizgisi arasında ekranda bundan az piksel kalırsa çizgiler yerine alan yarı saydam doldurulur. */
const MIN_HATCH_SPACING_PX = 3;
/** Bir taramada en çok bu kadar desen çizgisi çizilir; fazlasında alan yarı saydam doldurulur. */
const MAX_HATCH_LINES = 6000;
/** Ekranda her iki yönde bundan küçük degrade, iki renginin ortasında düz dolgu olarak çizilir. */
const MIN_GRADIENT_PX = 6;

/** Desen çizgi ailesinin yönü, normali ve iki çizgisi arasındaki (normal yönünde, işaretli) aralık. */
function patternAxes(line: DxfHatchLine) {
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
function patternSteps(line: DxfHatchLine, box: number[]): [number, number] {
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
function drawPattern(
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
function ringPath(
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
const GRADIENT_NAMES: Record<string, string> = {
  LINEAR: 'Doğrusal',
  CYLINDER: 'Silindir',
  INVCYLINDER: 'Ters silindir',
  SPHERICAL: 'Küre',
  INVSPHERICAL: 'Ters küre',
  HEMISPHERICAL: 'Yarım küre',
  INVHEMISPHERICAL: 'Ters yarım küre',
  CURVED: 'Eğri',
  INVCURVED: 'Ters eğri',
};

/** Degradenin rengi: gerçek renk olduğu gibi (açık zeminde beyaz uç da beyazdır), ACI ekran paletinden. */
function gradientColor(color: number, aci: (color: number) => string): string {
  return color >= TRUE_COLOR
    ? '#' + (color - TRUE_COLOR).toString(16).padStart(6, '0')
    : aci(color);
}

/** İki #rrggbb rengin karışımı: k = 0 ilki, 1 ikincisi. */
function mixColors(a: string, b: string, k: number): string {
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
function tintColor(hex: string, tint: number): string {
  return mixColors(hex, tint >= 0.5 ? '#ffffff' : '#000000', Math.min(1, Math.abs(tint - 0.5) * 2));
}

/** Degradenin iki ekran rengi; ACI renkleri (katmana göre olanlar dahil) `aci` ile çevrilir. */
function gradientColors(g: DxfGradient, aci: (color: number) => string): [string, string] {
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
function drawGradient(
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

/**
 * MTEXT bağlantı noktasından yazı bloğunun sol alt köşesine (son satırın taban çizgisi) kayma, yazı eksenlerinde:
 * 1–3 üst, 4–6 orta, 7–9 alt; sütun sol, orta, sağ. Bağlantı yoksa (TEXT) kayma sıfırdır.
 */
function attachmentOffset(
  attachment: number | null | undefined,
  width: number,
  height: number,
): [number, number] {
  if (!attachment || attachment < 1 || attachment > 9) return [0, 0];
  const column = (attachment - 1) % 3,
    row = Math.floor((attachment - 1) / 3);
  return [(-width * column) / 2, (-height * (2 - row)) / 2];
}

/**
 * Değişen genişlikli çoklu çizginin dolu bantları, ekran koordinatında (`k` piksel / çizim birimi): genişliği
 * kesintisiz süren kenarlar tek çokgen olur ve ara köşelerde AutoCAD'deki gibi sivri birleşir (yaylarda ve köşelerde
 * boşluk kalmaz). Ekranda bir pikselden ince kenarlar `thin` yoluna ince çizgi olarak eklenir.
 */
function addBands(band: Path2D, thin: Path2D, s: [number, number][], widths: number[], k: number) {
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

/** Varlık başına sınır kutusu (minX, minY, maxX, maxY); her varlık listesi için bir kez hesaplanır. */
function boxes(entities: DxfEntity[]): Float64Array {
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

/**
 * Yazı bloğu, bağlantı noktasına göre ve döndürülmeden önce (çizim birimi): en uzun satır genişliğinde (tahmin),
 * satır sayısı kadar yüksek. Yerleştirilen yazının bloğu yerleşimindeki sütun kutusudur. Ters yazı bağlantı
 * noktasının öbür yanına uzanır.
 */
function textBlock(v: DxfEntity): { left: number; bottom: number; width: number; height: number } {
  const h = v.height ?? 0;
  const layout = laidOut(v) ? textLayout(v) : null;
  const lines = layout ? [] : textLines(v);
  const width = layout
    ? layout.width
    : Math.max(0, ...lines.map((t) => t.length)) * h * 0.6 * (v.widthFactor || 1);
  const height = layout ? layout.height : h + Math.max(0, lines.length - 1) * LINE_SPACING * h;
  const [dx, dy] = attachmentOffset(v.attachment, width, height);
  return { left: v.backward ? -dx - width : dx, bottom: dy, width, height };
}

/**
 * Okunamayacak kadar küçük yazının yeri, karşılaştırmada değişiklik gözden kaçmasın diye: yazı bloğu yarı saydam
 * boyanır; kesik desen verilirse (silinen) yalnızca çerçevesi kesik çizilir. Blok ekranda en az 2 piksel olur.
 */
function drawTextBlock(
  ctx: CanvasRenderingContext2D,
  v: DxfEntity,
  sx: number,
  sy: number,
  o: number,
  color: string,
  dash?: string,
) {
  const b = textBlock(v);
  const w = Math.max(b.width * o, 2),
    h = Math.max(b.height * o, 2);
  ctx.save();
  ctx.translate(sx, sy);
  // Y ekseni ters olduğundan saat yönünün tersindeki açı ekranda eksi yönde döner.
  if (v.angle) ctx.rotate((-v.angle * Math.PI) / 180);
  if (dash) {
    ctx.strokeStyle = color;
    ctx.lineWidth = 1.2;
    ctx.setLineDash(dash.split(',').map(Number));
    ctx.strokeRect(b.left * o, -b.bottom * o - h, w, h);
  } else {
    ctx.fillStyle = color;
    ctx.globalAlpha *= 0.6;
    ctx.fillRect(b.left * o, -b.bottom * o - h, w, h);
  }
  ctx.restore();
}

const contains = (outer: DxfBox, inner: DxfBox) =>
  inner.minX >= outer.minX &&
  inner.minY >= outer.minY &&
  inner.maxX <= outer.maxX &&
  inner.maxY <= outer.maxY;

/** Görünüm penceresinde kağıttaki noktanın modeldeki karşılığı (pencere ölçeği ve dönüşüyle). */
function paperToModel(vp: DxfViewport, x: number, y: number): Point {
  const t = (-(vp.twist ?? 0) * Math.PI) / 180;
  const c = Math.cos(t) / vp.scale,
    s = Math.sin(t) / vp.scale;
  const dx = x - vp.center[0],
    dy = y - vp.center[1];
  return { x: vp.viewCenter[0] + c * dx - s * dy, y: vp.viewCenter[1] + s * dx + c * dy };
}

/** Model noktasının pencereden kâğıda düştüğü yer (paperToModel'in tersi). */
function modelToPaper(vp: DxfViewport, x: number, y: number): Point {
  const t = ((vp.twist ?? 0) * Math.PI) / 180;
  const c = Math.cos(t) * vp.scale,
    s = Math.sin(t) * vp.scale;
  const dx = x - vp.viewCenter[0],
    dy = y - vp.viewCenter[1];
  return { x: vp.center[0] + c * dx - s * dy, y: vp.center[1] + s * dx + c * dy };
}

/** Pencerenin kağıttaki sınırı: kırpma çokgeni ya da dikdörtgeni. */
function viewportOutline(vp: DxfViewport): [number, number][] {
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
function insideViewport(vp: DxfViewport, x: number, y: number): boolean {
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
const TRUE_COLOR = 0x1000000;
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
function screenColor(color: number, dark: boolean): string | undefined {
  return color >= TRUE_COLOR
    ? trueColor(color, dark)
    : (dark ? ACI_DARK_FULL : ACI_LIGHT_FULL)[color];
}

/** Bilgi aracında tıklama toleransı (ekran pikseli). */
const PICK_TOLERANCE_PX = 6;
/** Disiplin renkleri (belge türü koduna göre), koyu ve açık zeminde okunur tonlarla; listede olmayan türler ek renklerden. */
const DISCIPLINE_COLORS: Record<'dark' | 'light', Record<string, string>> = {
  dark: {
    MIM: '#f87171',
    STA: '#60a5fa',
    ELK: '#fbbf24',
    MEK: '#4ade80',
    VAZ: '#c084fc',
    APL: '#22d3ee',
    DIG: '#fb923c',
  },
  light: {
    MIM: '#dc2626',
    STA: '#2563eb',
    ELK: '#b45309',
    MEK: '#15803d',
    VAZ: '#7e22ce',
    APL: '#0e7490',
    DIG: '#c2410c',
  },
};
const EXTRA_DISCIPLINE_COLORS = ['#ec4899', '#14b8a6', '#84cc16', '#a78bfa', '#f472b6'];

/**
 * Üst üste açılan disiplin (REQ-M05-24): projenin DXF çizimi olan öteki dosyası. Tek renkte, ayarlanabilir
 * saydamlıkla çizilir; büyük çizimlerde görünür alan, ana çizim gibi parça parça yüklenir.
 */
interface Overlay {
  file: ProjectFile;
  data: DxfData | null;
  color: string;
  /** Opaklık, 0,1–1. */
  opacity: number;
  visible: boolean;
  loading: boolean;
  error?: string;
  /** Açık projeyle koordinat ya da birim uyuşmazlığı. */
  warning?: string;
}

/** Nesneye yakalamada imlecin çevresinde aranan uzaklık (ekran pikseli). */
const SNAP_PX = 10;
/** Yakalamanın çalıştığı işaretleme araçları (iki noktalı ve çoklu çizgi); not, metin, serbest çizim ve vurgulamada yok. */
const SNAPPING_MARKUPS: MarkupKind[] = [
  'line',
  'polyline',
  'rect',
  'circle',
  'cloud',
  'arrow',
  'dimension',
];
const SNAP_STORAGE_KEY = 'dxf-viewer.snap';

/** Metin işaretlemesinin yazı yüksekliği, eklendiği andaki ekran pikseli (sonra çizimle büyüyüp küçülür). */
const MARKUP_TEXT_PX = 15;
/** Alan ölçümünde ilk noktaya bu kadar yakın tıklanınca şekil kapanır (ekran pikseli). */
const CLOSE_DISTANCE_PX = 8;

/** DXF türlerinin okunur adları (nesne bilgisi). */
const ENTITY_NAMES: Record<string, string> = {
  LINE: 'Çizgi',
  LWPOLYLINE: 'Çoklu çizgi',
  POLYLINE: 'Çoklu çizgi',
  CIRCLE: 'Çember',
  ARC: 'Yay',
  ELLIPSE: 'Elips',
  SPLINE: 'Eğri (spline)',
  TEXT: 'Yazı',
  MTEXT: 'Çok satırlı yazı',
  ATTRIB: 'Öznitelik',
  POINT: 'Nokta',
  HATCH: 'Tarama',
  SOLID: 'Dolgu (SOLID)',
  WIPEOUT: 'Örtü',
  LEADER: 'Öncü',
  MULTILEADER: 'Çoklu öncü',
  INSERT: 'Blok referansı',
  DIMENSION: 'Ölçü',
  ARC_DIMENSION: 'Yay uzunluğu ölçüsü',
  LARGE_RADIAL_DIMENSION: 'Kırık yarıçap ölçüsü',
  ACAD_TABLE: 'Tablo',
  REGION: 'Bölge',
  '3DSOLID': 'Katı',
  OLE2FRAME: 'OLE nesnesi',
};
const entityName = (type: string) =>
  ENTITY_NAMES[type] ? `${ENTITY_NAMES[type]} (${type})` : type;
const numberText = (n: number, digits = 2) =>
  n.toLocaleString('tr-TR', { maximumFractionDigits: digits });
const pointText = ([x, y]: [number, number]) => `X ${numberText(x, 3)} · Y ${numberText(y, 3)}`;

/** Nesne bilgisi satırı; renk satırında örnek renk kutusu. */
interface InfoRow {
  label: string;
  value: string;
  swatch?: string;
}

@Component({
  selector: 'app-viewer',
  host: {
    '(document:keydown)': 'onKey($event)',
    '(document:fullscreenchange)': 'onFullscreenChange()',
  },
  imports: [FormsModule, RouterLink, LocalDatePipe, LocalNumberPipe],
  styleUrl: './viewer.css',
  templateUrl: './viewer.html',
})
export class Viewer implements OnInit {
  private readonly api = inject(Api);
  private readonly message = inject(MessageService);
  private readonly router = inject(Router);
  private readonly sanitizer = inject(DomSanitizer);

  readonly id = input.required<string>();
  readonly fileId = input.required<string>();
  /** Dosya listesinden "Karşılaştır" ile açılınca: "previous" önceki sürümle (son iki sürüm), sayı o dosyayla karşılaştırılır. */
  // Sorgu parametresi "compare" router input binding ile bağlanır; sınıfta aynı adda metot olduğundan takma ad gerekir.
  // eslint-disable-next-line @angular-eslint/no-input-rename
  readonly compareWith = input<string | undefined>(undefined, { alias: 'compare' });

  private readonly canvas = viewChild<ElementRef<HTMLCanvasElement>>('canvas');
  /** Yakalama işaretinin çizildiği üst tuval: fare kıpırdadıkça yalnız o yenilenir, büyük çizim yeniden çizilmez. */
  private readonly overlayCanvas = viewChild<ElementRef<HTMLCanvasElement>>('overlay');
  private readonly container = viewChild<ElementRef<HTMLDivElement>>('container');
  private readonly layoutRef = viewChild<ElementRef<HTMLDivElement>>('layout');

  protected readonly file = signal<ProjectFile | null>(null);
  protected readonly versions = signal<ProjectFile[]>([]);
  protected readonly dxf = signal<DxfData | null>(null);
  /** Seçilen sürümle nesne düzeyinde fark (EPYS-0019); açıkken aynı kalan çizim soluk, farklar renkli çizilir. */
  protected readonly diff = signal<DxfComparison | null>(null);
  protected readonly comparing = signal(false);
  protected comparisonId: number | null = null;
  protected readonly diffShown = signal<Record<ChangeKind, boolean>>({
    added: true,
    deleted: true,
    changed: true,
  });
  /** Seçili değişiklik alanı (diff().areas içindeki sıra); -1: seçili değil. */
  protected readonly areaIndex = signal(-1);
  protected readonly changeKinds: { kind: ChangeKind; label: string }[] = [
    { kind: 'added', label: 'Eklenen' },
    { kind: 'deleted', label: 'Silinen' },
    { kind: 'changed', label: 'Değişen' },
  ];
  protected readonly pdfUrl = signal<SafeResourceUrl | null>(null);
  /** Projenin bütün işaretlemeleri; gösterilenler açık dosyanın, önceki sürümlerinin ve açık disiplinlerin notlarıdır. */
  private readonly allMarkups = signal<Markup[]>([]);
  protected readonly markups = computed(() => {
    const d = this.file();
    if (!d) return [];
    const version = new Map(this.versions().map((x) => [x.id, x.version]));
    const disciplines = new Set(
      this.overlays()
        .filter((o) => o.visible)
        .map((o) => o.file.id),
    );
    return this.allMarkups().filter(
      (i) =>
        i.fileId === d.id ||
        (version.get(i.fileId) ?? Infinity) < d.version ||
        disciplines.has(i.fileId),
    );
  });

  // ---- Disiplinleri üst üste açma (REQ-M05-24, KH-11)
  private readonly allFiles = signal<ProjectFile[]>([]);
  private readonly typeNames = signal(new Map<string, string>());
  protected readonly overlays = signal<Overlay[]>([]);
  /** Açık projenin disiplin görünümü: disiplinler üst üste açıkken o da kendi disiplin renginde çizilir (istenirse özgün renkleriyle). */
  protected readonly mainStyle = signal({ visible: true, opacity: 1, ownColors: false });
  /**
   * Eklenebilecek disiplinler: projenin DXF çizimi olan öteki güncel dosyaları. Açık paftanın kendi sürümleri
   * disiplin değildir (onlar sürüm karşılaştırmasıyla incelenir).
   */
  protected readonly overlayCandidates = computed(() => {
    const versions = new Set(this.versions().map((x) => x.id));
    return this.allFiles().filter(
      (x) =>
        x.isCurrent &&
        x.hasDxf &&
        !versions.has(x.id) &&
        x.id !== this.file()?.id &&
        !this.overlays().some((o) => o.file.id === x.id),
    );
  });
  /** Disiplinler üst üste açıkken işaretlemenin ait olacağı dosya (EPYS-0018); boşsa açık dosya. */
  protected readonly markupTarget = signal<number | null>(null);
  private readonly noLayers = new Set<string>();
  private loads = 0;
  protected readonly error = signal<string | null>(null);
  protected readonly hiddenLayers = signal<Set<string>>(new Set());
  protected readonly tool = signal<Tool>('pan');
  protected readonly cursor = signal<Point | null>(null);

  // ---- Nesneye yakalama: ölçüm ve çizim işaretlemesinde uç nokta, orta nokta, merkez ve kesişime yapışma.
  protected readonly snapOn = signal(true);
  protected readonly snapKinds = signal<ReadonlySet<SnapKind>>(
    new Set(SNAP_KINDS.map((s) => s.kind)),
  );
  protected readonly snapKindList = SNAP_KINDS;
  /** İmlecin yakaladığı nokta; yoksa imleç serbest. */
  protected readonly snap = signal<SnapPoint | null>(null);
  protected readonly measurement = signal<{ a: Point; b: Point | null } | null>(null);
  /** Alan ölçümü (REQ-M05-23): çokgenin köşeleri, çizim koordinatı; kapatılınca ölçüm tamamlanır. */
  protected readonly areaPoints = signal<Point[]>([]);
  protected readonly areaClosed = signal(false);
  /** Bilgi aracıyla tıklanan nesne (REQ-M05-23); "none": tıklanan yerde nesne yok. */
  protected readonly picked = signal<DxfPick | 'none' | null>(null);
  private readonly pickedEntities = computed(() => {
    const p = this.picked();
    return p && p !== 'none' ? [p.entity] : [];
  });
  private pickSeq = 0;
  protected readonly fullscreen = signal(false);
  protected readonly noteDraft = signal<{ world: Point; screen: Point } | null>(null);
  protected noteText = '';

  // ---- İşaretleme (REQ-M05-28…31): not eklenir, açıklama yazılır, not kapatılır ya da yeniden açılır.
  protected readonly markupTools = MARKUP_TOOLS;
  protected readonly markupColors = MARKUP_COLORS;
  protected readonly markupLabels = MARKUP_LABELS;
  protected readonly markupIcons = MARKUP_ICONS;
  protected readonly markupKind = signal<MarkupKind>('pin');
  protected readonly markupColor = signal(MARKUP_COLORS[0]);
  /** Çizilmekte olan işaretleme; tamamlanınca (done) not kutusu açılır. */
  protected readonly draft = signal<{
    kind: MarkupKind;
    points: Point[];
    entities?: DxfEntity[];
    done: boolean;
  } | null>(null);
  /** Serbest çizimde fare basılı. */
  private freehand = false;
  protected readonly saving = signal(false);
  /** Açıklama yazılan not. */
  protected readonly responding = signal<number | null>(null);
  protected responseText = '';
  protected readonly markupHint = computed(
    () => MARKUP_TOOLS.find((t) => t.kind === this.markupKind())?.hint ?? '',
  );
  protected pdfPage = 1;
  protected readonly showResolved = signal(false);
  protected readonly selectedRegion = signal<DxfRegion | null>(null);
  protected regionFilter = '';
  /** Parçalı yüklenen çizimde ekrandaki varlık sayısı. */
  protected readonly viewInfo = signal<{
    shown: number;
    total: number;
    simplified: boolean;
  } | null>(null);
  protected readonly viewLoading = signal(false);

  /** Aynı paftanın önceki sürümlerine bırakılan notlar da gösterilsin mi (revizyonda düzeltmeleri izlemek için). */
  protected readonly showPrevious = signal(true);

  protected readonly isPdf = computed(
    () => this.file()?.fileName.toLowerCase().endsWith('.pdf') ?? false,
  );
  /**
   * Gösterilen görünüm: DXF çizimi ya da PDF/A pafta. Gömülü DXF'i olan PDF/A, DXF görünümünde açılır; kullanıcı PDF/A
   * görünümüne geçebilir (REQ-M05-25). DXF açılamazsa PDF/A gösterilir ve neden bildirilir (REQ-M05-26).
   */
  protected readonly mode = signal<View>('dxf');
  /** DXF görünümü açılamadığında nedeni (PDF/A görünümüne düşüldü). */
  protected readonly dxfError = signal<string | null>(null);
  /** Hem DXF hem PDF/A görünümü olan dosya: görünüm seçici gösterilir. */
  protected readonly hasBothViews = computed(() => this.isPdf() && (this.file()?.hasDxf ?? false));
  /**
   * Açık kağıt alanı düzeni (sekme); model alanındayken null. Düzende koordinatlar kağıt birimidir; işaretleme,
   * karşılaştırma ve disiplinler model alanına özgüdür.
   */
  protected readonly space = signal<number | null>(null);
  protected readonly inLayout = computed(() => this.space() !== null);
  /** Açık düzenin içeriği (yüklenirken null). */
  protected readonly layout = signal<DxfLayoutData | null>(null);
  protected readonly layoutLoading = signal(false);
  private readonly layoutCache = new Map<number, DxfLayoutData>();
  /** Alanların son görünümleri (merkez, ölçek); sekmeler arasında geçişte korunur. Model alanının anahtarı -1. */
  private readonly spaceViews = new Map<number, { center: Point; scale: number }>();
  /** Pencere içinde çizerken kesikli çizgi desenlerinin ölçek çarpanı ($PSLTSCALE açıksa 1 / pencere ölçeği). */
  private linetypeFactor = 1;
  /**
   * Düzenin kağıttaki varlıkları, pencerelerin araya girdiği yerlerden bölünmüş (çizim sırası korunur): i. parçadan
   * sonra i. pencere çizilir. Diziler düzen değişene kadar aynı kalır (sınır kutusu önbelleği bunlara bağlıdır).
   */
  private readonly layoutParts = computed(() => {
    const l = this.layout();
    if (!l) return [];
    const parts: DxfEntity[][] = [];
    let from = 0;
    for (const vp of l.viewports) {
      const to = Math.max(from, Math.min(vp.order, l.entities.length));
      parts.push(l.entities.slice(from, to));
      from = to;
    }
    parts.push(l.entities.slice(from));
    return parts;
  });
  protected readonly paperUnit = computed(() => (this.layout()?.inches ? 'inç' : 'mm'));
  /** Düzende imlecin altındaki pencerenin gösterdiği model noktası. */
  protected readonly cursorModel = computed(() => {
    const p = this.cursor();
    const vp = p ? this.viewportAt(p) : null;
    return p && vp ? paperToModel(vp, p.x, p.y) : null;
  });
  /** Açık çizimin çizgi tipleri (karşılaştırmadaki önceki sürümün nesneleri de bunlarla çizilir). */
  private readonly linetypes = computed<Linetypes>(() => {
    const d = this.dxf();
    const patterns = new Map(
      Object.entries(d?.linetypes ?? {}).map(([name, pattern]) => [
        name.toLowerCase(),
        { pattern, length: pattern.reduce((sum, e) => sum + Math.abs(e), 0) },
      ]),
    );
    const shapes = new Map(
      Object.entries(d?.linetypeShapes ?? {}).map(([name, list]) => [name.toLowerCase(), list]),
    );
    const layers = new Map(
      (d?.layers ?? []).filter((k) => k.linetype).map((k) => [k.name, k.linetype!]),
    );
    return { patterns, shapes, layers, scale: d?.linetypeScale || 1 };
  });
  /** Katmanların çizgi kalınlıkları ve varsayılan kalınlık (mm'nin yüzde biri). */
  private readonly lineweights = computed(() => {
    const d = this.dxf();
    const layers = new Map(
      (d?.layers ?? []).filter((k) => k.lineweight != null).map((k) => [k.name, k.lineweight!]),
    );
    return { layers, fallback: d?.lineweightDefault ?? 25 };
  });
  /** Saydam katmanların opaklıkları (0–255). */
  private readonly alphas = computed(
    () =>
      new Map(
        (this.dxf()?.layers ?? []).filter((k) => k.alpha != null).map((k) => [k.name, k.alpha!]),
      ),
  );
  /** Çizgi kalınlıkları gösteriliyor mu (AutoCAD'deki LWT düğmesi); çizim, dosyanın kendi ayarıyla ($LWDISPLAY) açılır. */
  protected readonly lineweightsShown = signal(false);
  /** Önceki sürümlere bırakılmış not sayısı (çözülenler dahil; yalnızca açık görünümün notları). */
  protected readonly previousCount = computed(
    () =>
      this.markups().filter(
        (i) => this.markupVersion(i) !== null && this.markupSpace(i) === this.mode(),
      ).length,
  );
  protected readonly visibleMarkups = computed(() =>
    this.markups().filter(
      (i) =>
        this.markupSpace(i) === this.mode() &&
        (this.showResolved() || !i.isResolved) &&
        (this.showPrevious() || this.markupVersion(i) === null),
    ),
  );
  /** Karşılaştırılabilecek sürümler: DXF çizimi olanlar. */
  protected readonly comparableVersions = computed(() => this.versions().filter((s) => s.hasDxf));
  /**
   * Karşılaştırılabilecek öteki dosyalar: projedeki, bu paftanın sürümü olmayan DXF çizimli dosyalar (adı revizyon
   * kuralına uymayan ya da başka belge türündeki çizimler); türe, ada ve yeniden eskiye sürüme göre.
   */
  protected readonly otherComparables = computed(() => {
    const versions = new Set(this.versions().map((x) => x.id));
    return this.allFiles()
      .filter((x) => x.hasDxf && !versions.has(x.id) && x.id !== this.file()?.id)
      .sort(
        (a, b) =>
          a.discipline.localeCompare(b.discipline) ||
          a.fileName.localeCompare(b.fileName, 'tr') ||
          b.version - a.version,
      );
  });

  /** Karşılaştırmanın başlığı: aynı paftanın sürümlerinde "v1 → v2", ayrı dosyalarda dosya adları. */
  protected diffTitle(f: DxfComparison) {
    return f.sameSheet === false
      ? `${f.before.fileName} → ${f.after.fileName}`
      : `v${f.before.version} → v${f.after.version}`;
  }
  /**
   * Alan ölçümünün alanı ve çevresi; kapanmamış şekilde imleç son köşe sayılır. Düzende köşelerin hepsi aynı görünüm
   * penceresindeyse scale o pencerenin ölçeğidir (ölçüm modeldeki karşılığıyla da gösterilir).
   */
  protected readonly areaMeasure = computed(() => {
    const points = [...this.areaPoints()];
    const cursor = this.cursor();
    if (!this.areaClosed() && cursor && this.tool() === 'area' && points.length)
      points.push(cursor);
    if (points.length < 2) return null;
    let area = 0,
      perimeter = 0;
    for (let i = 0; i < points.length; i++) {
      const a = points[i],
        b = points[(i + 1) % points.length];
      area += a.x * b.y - b.x * a.y;
      // İki noktada kapanış kenarı ilk kenarın aynısıdır.
      if (i + 1 < points.length || points.length > 2) perimeter += Math.hypot(b.x - a.x, b.y - a.y);
    }
    return {
      area: Math.abs(area) / 2,
      perimeter,
      scale: this.commonViewport(points)?.scale ?? null,
    };
  });
  /**
   * Tıklanan nesnenin özellikleri: tür, kaynağı, katman, renk, çizgi tipi, kalınlık, saydamlık ve ölçüleri. Düzende
   * kağıttaki nesnenin ölçüleri kağıt biriminde, pencereden seçilen model nesnesininkiler model birimindedir.
   */
  protected readonly pickRows = computed<InfoRow[]>(() => {
    const p = this.picked();
    const d = this.dxf();
    if (!p || p === 'none' || !d) return [];
    const v = p.entity;
    const onPaper = p.space === 'paper';
    const lengthText = (n: number) => (onPaper ? this.paperLengthText(n) : this.lengthText(n));
    const layer = d.layers.find((k) => k.name === v.layer);
    const rows: InfoRow[] = [{ label: 'Tür', value: entityName(v.type) }];
    if (this.inLayout())
      rows.push({
        label: 'Bulunduğu yer',
        value: onPaper ? 'Kağıt (düzen)' : 'Model (görünüm penceresinden)',
      });
    const source = p.source;
    if (source?.blockName) rows.push({ label: 'Blok', value: source.blockName });
    else if (source && source.type !== v.type)
      rows.push({ label: 'Parçası olduğu nesne', value: entityName(source.type) });
    rows.push({ label: 'Katman', value: v.layer, swatch: this.layerColor(layer?.color ?? 7) });

    const color = v.color;
    const own = color != null && (color >= TRUE_COLOR || (color > 0 && color < 256));
    const colorValue = !own
      ? `Katmana göre (${(layer?.color ?? 7) >= TRUE_COLOR ? this.rgbText(layer!.color) : 'ACI ' + (layer?.color ?? 7)})`
      : color! >= TRUE_COLOR
        ? this.rgbText(color!)
        : `ACI ${color}`;
    rows.push({
      label: 'Renk',
      value: colorValue,
      swatch: this.layerColor(own ? color! : (layer?.color ?? 7)),
    });

    const isText = v.type === 'TEXT' || v.type === 'MTEXT';
    if (!isText && v.type !== 'POINT') {
      rows.push({
        label: 'Çizgi tipi',
        value: v.linetype ?? `Katmana göre (${layer?.linetype ?? 'Continuous'})`,
      });
      const weight = (w: number | null | undefined) =>
        w == null || w < 0
          ? `varsayılan, ${numberText((d.lineweightDefault ?? 25) / 100)} mm`
          : `${numberText(w / 100)} mm`;
      rows.push({
        label: 'Çizgi kalınlığı',
        value:
          v.lineweight == null
            ? `Katmana göre (${weight(layer?.lineweight)})`
            : v.lineweight === -2
              ? 'Bloğa göre'
              : weight(v.lineweight),
      });
    }
    const alpha = v.alpha ?? layer?.alpha;
    if (alpha != null && alpha >= 0)
      rows.push({
        label: 'Saydamlık',
        value: `%${Math.round((1 - alpha / 255) * 100)}${v.alpha == null ? ' (katmana göre)' : ''}`,
      });

    const n = v.points;
    switch (v.type) {
      case 'LINE':
        rows.push(
          { label: 'Başlangıç', value: pointText(n[0]) },
          { label: 'Bitiş', value: pointText(n[n.length - 1]) },
        );
        rows.push({
          label: 'Açı',
          value: `${numberText(((Math.atan2(n[1][1] - n[0][1], n[1][0] - n[0][0]) * 180) / Math.PI + 360) % 360)}°`,
        });
        break;
      case 'CIRCLE':
      case 'ARC':
        rows.push(
          { label: 'Merkez', value: pointText(n[0]) },
          { label: 'Yarıçap', value: lengthText(v.radius ?? 0) },
        );
        if (v.type === 'ARC')
          rows.push({
            label: 'Açılar',
            value: `${numberText(v.startAngle ?? 0)}° – ${numberText(v.endAngle ?? 360)}°`,
          });
        break;
      case 'LWPOLYLINE':
      case 'POLYLINE':
        rows.push(
          { label: 'Köşe sayısı', value: String(n.length) },
          { label: 'Kapalı', value: v.isClosed ? 'Evet' : 'Hayır' },
        );
        if (v.widths?.length === 1)
          rows.push({ label: 'Genişlik', value: lengthText(v.widths[0]) });
        break;
      case 'HATCH':
      case 'SOLID':
        if (v.gradient) {
          const g = v.gradient;
          const details = [
            GRADIENT_NAMES[g.name] ?? g.name,
            g.angle ? `${numberText(g.angle)}°` : '',
            g.shift ? 'ortalanmamış' : '',
          ];
          rows.push({ label: 'Dolgu', value: `Degrade: ${details.filter(Boolean).join(', ')}` });
          const aci = (c: number) => this.layerColor(c && c < 256 ? c : (layer?.color ?? 7));
          const name = (c: number) =>
            c >= TRUE_COLOR ? this.rgbText(c) : c > 0 && c < 256 ? `ACI ${c}` : 'Katmana göre';
          rows.push({
            label: 'Degrade rengi 1',
            value: name(g.color1),
            swatch: gradientColor(g.color1, aci),
          });
          if (g.color2 != null)
            rows.push({
              label: 'Degrade rengi 2',
              value: name(g.color2),
              swatch: gradientColor(g.color2, aci),
            });
          else
            rows.push({
              label: 'Degrade rengi 2',
              value: `Tek renk, ${(g.tint ?? 1) >= 0.5 ? 'açık' : 'koyu'} ton`,
              swatch: tintColor(gradientColor(g.color1, aci), g.tint ?? 1),
            });
        } else if (v.pattern) rows.push({ label: 'Desen', value: v.pattern });
        if (v.rings && v.rings.length > 1)
          rows.push({ label: 'Sınır sayısı', value: String(v.rings.length) });
        break;
      default:
        if (isText || v.type === 'POINT') rows.push({ label: 'Konum', value: pointText(n[0]) });
    }
    if (isText) {
      rows.push(
        { label: 'Yazı', value: v.text ?? '' },
        { label: 'Yazı yüksekliği', value: lengthText(v.height ?? 0) },
      );
      if (v.angle) rows.push({ label: 'Açı', value: `${numberText(v.angle)}°` });
      rows.push({
        label: 'Yazı tipi',
        value: [fontLabel(v.font), v.bold ? 'kalın' : '', v.italic ? 'italik' : '']
          .filter(Boolean)
          .join(', '),
      });
    }
    if (p.length != null)
      rows.push({
        label: v.isClosed || v.type === 'CIRCLE' ? 'Çevre' : 'Uzunluk',
        value: lengthText(p.length),
      });
    if (p.area != null)
      rows.push({
        label: 'Alan',
        value: onPaper ? this.paperAreaText(p.area) : this.areaText(p.area),
      });
    if (source?.handle) rows.push({ label: 'AutoCAD tanıtıcısı', value: source.handle });
    return rows;
  });
  protected readonly measuredLength = computed(() => {
    const o = this.measurement();
    return o?.b ? Math.hypot(o.b.x - o.a.x, o.b.y - o.a.y) : null;
  });
  /** Düzende ölçülen mesafenin metni (kağıtta; iki nokta aynı penceredeyse modeldeki karşılığıyla). */
  protected readonly measuredText = computed(() => {
    const o = this.measurement();
    return o?.b ? this.distanceText(o.a, o.b) : '';
  });
  protected readonly unitName = computed(
    () => ({ 4: 'mm', 5: 'cm', 6: 'm' })[this.dxf()?.unit ?? 6] ?? 'birim',
  );

  // Görünüm: dünya koordinatındaki merkez ve ölçek (piksel / birim).
  private center: Point = { x: 0, y: 0 };
  private scale = 1;
  private width = 0;
  private height = 0;
  private drag: { x: number; y: number; onPointerMove: boolean } | null = null;
  private drawRequest = 0;
  private pdfObjectUrl: string | null = null;
  private readonly dark = matchMedia('(prefers-color-scheme: dark)').matches;
  /** Tuvalin arka planı (düzende kâğıdın rengi); örtüler (WIPEOUT) bu renkle doldurulur. */
  private readonly background = this.dark ? '#0b1220' : '#fbfbf8';
  /** Düzende kâğıdın dışında kalan zemin. */
  private readonly desk = this.dark ? '#1b2436' : '#d5d9e0';
  /** Bilgi aracıyla seçilen nesnenin vurgu rengi. */
  private readonly pickColor = this.dark ? '#22d3ee' : '#0891b2';
  /** Karşılaştırma renkleri: eklenen yeşil, silinen kırmızı, değişen turuncu. */
  protected readonly diffColor: Record<ChangeKind, string> = this.dark
    ? { added: '#4ade80', deleted: '#f87171', changed: '#fb923c' }
    : { added: '#16a34a', deleted: '#dc2626', changed: '#ea580c' };

  /** Gösterge rengi; silinenler çizimdeki gibi kesik görünür. */
  protected diffSwatch(kind: ChangeKind): string {
    const color = this.diffColor[kind];
    return kind === 'deleted'
      ? `repeating-linear-gradient(90deg, ${color} 0 4px, transparent 4px 6px)`
      : color;
  }
  private readonly boxCache = new WeakMap<DxfEntity[], Float64Array>();
  // Parçalı yükleme: dosya başına en son yüklenen alan ve bekleyen isteğin sıra numarası.
  private readonly loadedArea = new Map<
    number,
    { box: DxfBox; pixel: number; simplified: boolean }
  >();
  private readonly requestSeq = new Map<number, number>();
  private lastView = '';
  private viewTimer?: ReturnType<typeof setTimeout>;

  constructor() {
    // Yakalama tercihi tarayıcıda saklanır.
    try {
      const saved = JSON.parse(localStorage.getItem(SNAP_STORAGE_KEY) ?? 'null') as {
        on: boolean;
        kinds: SnapKind[];
      } | null;
      if (saved) {
        this.snapOn.set(saved.on);
        this.snapKinds.set(
          new Set(saved.kinds.filter((k) => SNAP_KINDS.some((s) => s.kind === k))),
        );
      }
    } catch {
      /* bozuk kayıt: varsayılanlar */
    }
    inject(DestroyRef).onDestroy(() => {
      if (this.pdfObjectUrl) URL.revokeObjectURL(this.pdfObjectUrl);
      this.observer?.disconnect();
      clearTimeout(this.viewTimer);
    });
  }
  private observer?: ResizeObserver;

  async ngOnInit() {
    const projectId = Number(this.id());
    const fileId = Number(this.fileId());
    try {
      const [files, markers, disciplines] = await Promise.all([
        this.api.files(projectId),
        this.api.markups(projectId),
        this.api.disciplines().catch(() => []),
      ]);
      this.allFiles.set(files);
      this.typeNames.set(new Map(disciplines.map((t) => [t.code, t.name])));
      const d = files.find((x) => x.id === fileId);
      if (!d) throw new Error('Dosya bulunamadı.');
      this.file.set(d);
      const key = sheetKey(d.fileName);
      this.versions.set(
        files
          .filter((x) => x.discipline === d.discipline && sheetKey(x.fileName) === key)
          .sort((a, b) => b.version - a.version),
      );
      // Bu sürümün notları ve aynı paftanın önceki sürümlerine bırakılmış notlar (koordinatlar sürümler arasında ortaktır).
      this.allMarkups.set(markers);

      if (!d.hasDxf) {
        this.mode.set('pdf');
        await this.loadPdf();
        return;
      }
      try {
        const data = await this.api.dxf(d.id);
        this.lineweightsShown.set(data.lineweightDisplay ?? false);
        this.dxf.set(data);
        void this.loadFonts(d.id);
        // Tuval, veri geldikten sonra şablona eklenir; ölçüm bir sonraki karede yapılır.
        requestAnimationFrame(() => this.setupCanvas());
        // EPYS-0019: sürüm seçilmeden karşılaştırma istendiyse önceki sürümle (dosya listesinde son iki sürüm).
        const wanted = this.compareWith();
        const target = wanted === 'previous' ? this.previousVersion()?.id : Number(wanted) || null;
        if (target) void this.compare(target);
      } catch (e) {
        if (!this.isPdf()) throw e;
        // REQ-M05-26: gömülü DXF açılamazsa PDF/A görünümü gösterilir ve kullanıcı bilgilendirilir.
        this.dxfError.set(errorMessage(e));
        this.mode.set('pdf');
        await this.loadPdf();
      }
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  /** İstenmiş SHX yazı tipleri (dosya başına bir kez). */
  private readonly fontRequests = new Set<number>();

  /**
   * Çizimin SHX yazı tiplerini ister; gelince yazılar o yazı tipleriyle yeniden ölçülüp çizilir. Gelmezse (sunucuda
   * yazı tipi yok, hata) yazılar varsayılan yazı tipiyle kalır.
   */
  private async loadFonts(fileId: number) {
    if (this.fontRequests.has(fileId)) return;
    this.fontRequests.add(fileId);
    try {
      const r = await this.api.dxfFonts(fileId);
      if (!Object.keys(r.fonts).length) return;
      addShxFonts(r);
      this.draw();
    } catch {
      // Yazı tipleri olmadan da çizilir.
    }
  }

  /** PDF/A paftasını bir kez indirip çerçevede gösterir. */
  private async loadPdf() {
    const d = this.file();
    if (!d || this.pdfObjectUrl) return;
    const blob = await this.api.fileContent(d.id);
    this.pdfObjectUrl = URL.createObjectURL(new Blob([blob], { type: 'application/pdf' }));
    this.pdfUrl.set(this.sanitizer.bypassSecurityTrustResourceUrl(this.pdfObjectUrl));
  }

  /** DXF ile PDF/A görünümü arasında geçiş (REQ-M05-25). */
  protected async switchView(view: View) {
    if (view === this.mode() || (view === 'dxf' && !this.dxf())) return;
    this.noteDraft.set(null);
    this.measurement.set(null);
    this.mode.set(view);
    if (view === 'pdf') {
      try {
        await this.loadPdf();
      } catch (e) {
        this.message.error(errorMessage(e));
      }
    } else {
      // Tuval gizliyken boyutlanmamış olabilir.
      requestAnimationFrame(() => {
        this.resize();
        this.draw();
      });
    }
  }

  /** Notun görünümü; eski kayıtlarda notun bırakıldığı dosyanın türünden çıkarılır. */
  protected markupSpace(i: Markup): View {
    if (i.space) return i.space;
    const name =
      this.versions().find((x) => x.id === i.fileId)?.fileName ?? this.file()?.fileName ?? '';
    return name.toLowerCase().endsWith('.pdf') ? 'pdf' : 'dxf';
  }

  /** Sürüm geçmişinden seçilen sürümü önizler (EPYS-0017 alternatif akış); görüntüleyici o dosyayla yeniden kurulur. */
  protected openVersion(fileId: number) {
    if (fileId !== this.file()?.id)
      void this.router.navigate(['/projects', this.id(), 'view', fileId]);
  }

  /** Paftanın güncel sürümü (arşiv sürümü açıkken bağlantı verilir). */
  protected currentVersion() {
    return this.versions().find((s) => s.isCurrent) ?? null;
  }

  /** Açık sürümden önceki (o ilk sürümse sonraki) DXF çizimli sürüm. */
  private previousVersion(): ProjectFile | undefined {
    const current = this.file();
    if (!current) return undefined;
    const others = this.comparableVersions().filter((s) => s.id !== current.id);
    return (
      others.filter((s) => s.version < current.version).sort((a, b) => b.version - a.version)[0] ??
      others.sort((a, b) => a.version - b.version)[0]
    );
  }

  // ---------------- Tuval ----------------
  private setupCanvas() {
    const container = this.container()?.nativeElement;
    if (!container) return;
    this.observer = new ResizeObserver(() => {
      this.resize();
      this.draw();
    });
    this.observer.observe(container);
    this.resize();
    this.fitTo();
  }

  private resize() {
    const container = this.container()?.nativeElement;
    const t = this.canvas()?.nativeElement;
    if (!container || !t) return;
    const ratio = devicePixelRatio || 1;
    this.width = container.clientWidth;
    this.height = container.clientHeight;
    for (const c of [t, this.overlayCanvas()?.nativeElement]) {
      if (!c) continue;
      c.width = Math.round(this.width * ratio);
      c.height = Math.round(this.height * ratio);
      c.style.width = `${this.width}px`;
      c.style.height = `${this.height}px`;
    }
  }

  protected fitTo(s: DxfBox | null | undefined = this.dxf()?.bounds) {
    if (!s || !this.width) return;
    const w = Math.max(s.maxX - s.minX, 1e-6);
    const h = Math.max(s.maxY - s.minY, 1e-6);
    this.center = { x: (s.minX + s.maxX) / 2, y: (s.minY + s.maxY) / 2 };
    this.scale = Math.min(this.width / w, this.height / h) * 0.88;
    this.draw();
  }

  /** Çizimin tamamını sığdırır; düzende kâğıdı ve içeriğini. */
  protected fitAll() {
    this.selectedRegion.set(null);
    const l = this.inLayout() ? this.layout() : null;
    this.fitTo(l ? (l.bounds ?? l.paper) : undefined);
  }

  /**
   * Model alanı (null) ile kağıt alanı düzenleri arasında geçiş. Her alanın görünümü korunur; düzen ilk açılışta
   * yüklenip kâğıda sığdırılır. Ölçüm, seçim ve not taslağı alanın koordinatında olduğundan temizlenir.
   */
  protected async openSpace(index: number | null) {
    const current = this.space();
    if (index === current) return;
    // Yüklenmekte olan düzenin henüz kendi görünümü yoktur.
    if (current === null || this.layout())
      this.spaceViews.set(current ?? -1, { center: { ...this.center }, scale: this.scale });
    this.measurement.set(null);
    this.areaPoints.set([]);
    this.areaClosed.set(false);
    this.pickSeq++;
    this.picked.set(null);
    this.snap.set(null);
    this.selectedRegion.set(null);
    this.noteDraft.set(null);
    this.draft.set(null);
    if (index !== null && this.tool() === 'markup') this.tool.set('pan');
    this.space.set(index);
    this.layout.set(null);
    this.lastView = '';
    if (index === null) {
      if (!this.restoreView(-1)) this.fitTo();
      return;
    }
    let data = this.layoutCache.get(index);
    if (!data) {
      this.draw();
      this.layoutLoading.set(true);
      try {
        data = await this.api.dxfLayout(this.dxf()!.fileId, index);
        this.layoutCache.set(index, data);
      } catch (e) {
        this.message.error(errorMessage(e));
        if (this.space() === index) await this.openSpace(null);
        return;
      } finally {
        this.layoutLoading.set(false);
      }
      if (this.space() !== index) return;
    }
    this.layout.set(data);
    if (!this.restoreView(index)) this.fitTo(data.bounds ?? data.paper);
    this.draw();
  }

  /** Alanın saklanan görünümüne döner; saklanmamışsa false. */
  private restoreView(key: number) {
    const v = this.spaceViews.get(key);
    if (!v) return false;
    this.center = { ...v.center };
    this.scale = v.scale;
    this.draw();
    return true;
  }

  /** Düzende noktayı içeren en üstteki görünüm penceresi; model alanında ya da pencere dışında null. */
  private viewportAt(p: Point): DxfViewport | null {
    const l = this.inLayout() ? this.layout() : null;
    if (!l) return null;
    for (let i = l.viewports.length - 1; i >= 0; i--)
      if (insideViewport(l.viewports[i], p.x, p.y)) return l.viewports[i];
    return null;
  }

  /** Noktaların hepsini içeren tek pencere (ölçüm modeldeki karşılığıyla da gösterilir); yoksa null. */
  private commonViewport(points: Point[]): DxfViewport | null {
    const vp = points.length ? this.viewportAt(points[0]) : null;
    return vp && points.every((p) => this.viewportAt(p) === vp) ? vp : null;
  }

  /**
   * Ölçülen mesafenin metni: model alanında çizim biriminde; düzende kağıt biriminde, iki nokta aynı penceredeyse
   * modeldeki karşılığıyla (kısa biçimde yalnızca model ölçüsü).
   */
  private distanceText(a: Point, b: Point, short = false) {
    const n = Math.hypot(b.x - a.x, b.y - a.y);
    if (!this.inLayout()) return this.lengthText(n);
    const vp = this.commonViewport([a, b]);
    if (!vp) return this.paperLengthText(n);
    return short
      ? this.lengthText(n / vp.scale)
      : `${this.lengthText(n / vp.scale)} (kağıtta ${this.paperLengthText(n)})`;
  }

  /** Alan ölçümünün alanı: düzende kağıtta, köşeler aynı penceredeyse modeldeki karşılığıyla. */
  protected measuredArea(m: { area: number; scale: number | null }, short = false) {
    if (!this.inLayout()) return this.areaText(m.area, short);
    if (!m.scale) return this.paperAreaText(m.area);
    const model = this.areaText(m.area / m.scale ** 2, short);
    return short ? model : `${model} (kağıtta ${this.paperAreaText(m.area)})`;
  }

  /** Alan ölçümünün çevresi: düzende kağıtta, köşeler aynı penceredeyse model biriminde. */
  protected measuredPerimeter(m: { perimeter: number; scale: number | null }) {
    if (!this.inLayout()) return this.lengthText(m.perimeter);
    return m.scale ? this.lengthText(m.perimeter / m.scale) : this.paperLengthText(m.perimeter);
  }

  protected goToRegion(b: DxfRegion) {
    this.toModel();
    this.selectedRegion.set(b);
    this.fitTo(b);
  }

  /** Model alanına özgü bir yere (bölge, not, değişiklik) gitmeden önce düzenden model alanına döner. */
  private toModel() {
    // Model alanına geçiş beklemeden (eşzamanlı) tamamlanır.
    if (this.inLayout()) void this.openSpace(null);
  }

  protected filteredRegions() {
    const f = this.regionFilter.trim().toLocaleUpperCase('tr-TR');
    const all = this.dxf()?.regions ?? [];
    return f ? all.filter((b) => b.name.toLocaleUpperCase('tr-TR').includes(f)) : all;
  }

  protected formatNumber(n: number) {
    return n.toLocaleString('tr-TR');
  }

  protected toggleLineweights() {
    this.lineweightsShown.update((x) => !x);
    this.draw();
  }

  protected zoom(floors: number) {
    this.scale *= floors;
    this.draw();
  }

  private toScreen(p: Point): Point {
    return {
      x: (p.x - this.center.x) * this.scale + this.width / 2,
      y: this.height / 2 - (p.y - this.center.y) * this.scale,
    };
  }

  private toWorld(sx: number, sy: number): Point {
    return {
      x: this.center.x + (sx - this.width / 2) / this.scale,
      y: this.center.y - (sy - this.height / 2) / this.scale,
    };
  }

  protected draw() {
    cancelAnimationFrame(this.drawRequest);
    this.drawRequest = requestAnimationFrame(() => this.drawNow());
  }

  private drawNow() {
    const t = this.canvas()?.nativeElement;
    const data = this.dxf();
    if (!t || !data) return;
    const ctx = t.getContext('2d')!;
    const ratio = devicePixelRatio || 1;
    ctx.setTransform(ratio, 0, 0, ratio, 0, 0);
    ctx.globalAlpha = 1;
    ctx.fillStyle = this.background;
    ctx.fillRect(0, 0, this.width, this.height);

    const view = this.visibleBox();
    const key = `${view.minX}|${view.minY}|${view.maxX}|${view.maxY}`;
    if (key !== this.lastView) {
      this.lastView = key;
      this.scheduleViewLoad();
    }

    const layerColors = new Map(data.layers.map((k) => [k.name, k.color]));
    const hidden = this.hiddenLayers();
    const fallback = this.dark ? '#cbd5e1' : '#374151';
    // ACI ya da gerçek renk; öteki değerler (katmana göre, model alanında kalan bloğa göre) katmanın rengini alır.
    const dark = this.dark;
    const colorOf = (c: number | null | undefined, layer: string) =>
      screenColor(
        c && (c >= TRUE_COLOR || (c > 0 && c < 256)) ? c : (layerColors.get(layer) ?? 7),
        dark,
      ) ?? fallback;
    // Çizgi kalınlığı: nesnenin, yoksa katmanının; eksi değerler (varsayılan, bloğa göre) çizimin varsayılanı.
    const weights = this.lineweights();
    const lineWidth = this.lineweightsShown()
      ? (v: DxfEntity) => {
          const w = v.lineweight ?? weights.layers.get(v.layer) ?? -3;
          return lineweightPixels(w < 0 ? weights.fallback : w);
        }
      : () => 1;
    // Saydamlık: nesnenin, yoksa katmanının opaklığı; model alanında kalan "bloğa göre" opaktır.
    const alphas = this.alphas();
    const opacity = (v: DxfEntity) => {
      const a = v.alpha ?? alphas.get(v.layer) ?? 255;
      return a < 0 || a >= 255 ? 1 : a / 255;
    };
    if (this.inLayout()) {
      // Kağıt alanı düzeni: kâğıt, kağıttaki nesneler ve aralarında görünüm pencereleri. İşaretleme, karşılaştırma ve
      // disiplinler model alanına özgüdür.
      const layout = this.layout();
      if (layout)
        this.drawLayout(
          ctx,
          layout,
          view,
          hidden,
          (v) => colorOf(v.color, v.layer),
          lineWidth,
          opacity,
          (c, v) => colorOf(c, v.layer),
        );
    } else this.drawModel(ctx, data, view, hidden, colorOf, lineWidth, opacity);

    // Bilgi aracıyla seçilen nesne parlak renkte, kalın ve hafif hâleli çizilir; dolgular yarı saydam. Düzende
    // pencereden seçilen model nesnesi penceresinin içinde vurgulanır.
    const picked = this.picked();
    const selected = this.pickedEntities();
    if (
      selected.length &&
      !(this.inLayout() && picked && picked !== 'none' && picked.space === 'model')
    )
      this.drawHighlight(ctx, selected, this.pickColor, view);

    this.drawArea(ctx);
    if (!this.inLayout()) this.drawMarkups(ctx, view);

    // Ölçüm çizgisi
    const o = this.measurement();
    const end = o?.b ?? (o && this.tool() === 'measure' ? this.cursor() : null);
    if (o && end) {
      const a = this.toScreen(o.a);
      const b = this.toScreen(end);
      ctx.setLineDash([6, 4]);
      ctx.strokeStyle = '#7c3aed';
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.moveTo(a.x, a.y);
      ctx.lineTo(b.x, b.y);
      ctx.stroke();
      ctx.setLineDash([]);
      ctx.font = '600 12px system-ui, sans-serif';
      ctx.textAlign = 'left';
      ctx.textBaseline = 'bottom';
      const text = this.inLayout()
        ? this.distanceText(o.a, end, true)
        : `${Math.hypot(end.x - o.a.x, end.y - o.a.y).toFixed(2)} ${this.unitName()}`;
      const mx = (a.x + b.x) / 2 + 8;
      const my = (a.y + b.y) / 2 - 6;
      ctx.fillStyle = this.dark ? 'rgba(11,18,32,.85)' : 'rgba(255,255,255,.9)';
      ctx.fillRect(mx - 4, my - 16, ctx.measureText(text).width + 8, 19);
      ctx.fillStyle = '#7c3aed';
      ctx.fillText(text, mx, my);
    }
    this.drawOverlay();
  }

  /** Model alanı: açık proje, üst üste açılan disiplinler ve karşılaştırma farkları. */
  private drawModel(
    ctx: CanvasRenderingContext2D,
    data: DxfData,
    view: DxfBox,
    hidden: Set<string>,
    colorOf: (c: number | null | undefined, layer: string) => string,
    lineWidth: (v: DxfEntity) => number,
    opacity: (v: DxfEntity) => number,
  ) {
    const diff = this.diff();
    // Disiplinler üst üste açıkken açık proje de (istenmedikçe) kendi disiplin renginde, ayarlanan opaklıkla çizilir.
    const disciplines = this.overlays().length > 0;
    const main = this.mainStyle();
    const mainColor = disciplines && !main.ownColors ? this.disciplineColor(this.file()!) : null;
    if (!disciplines || main.visible) {
      ctx.globalAlpha = (diff ? 0.28 : 1) * (disciplines ? main.opacity : 1);
      this.drawBatched(
        ctx,
        data.entities,
        hidden,
        view,
        mainColor ? () => mainColor : (v) => colorOf(v.color, v.layer),
        lineWidth,
        this.background,
        mainColor ? undefined : (c, v) => colorOf(c, v.layer),
        opacity,
      );
    }
    // Öteki disiplinler üstte, her biri kendi renginde ve opaklığında; örtüleri çizilmez (ana çizimi örtmesinler).
    for (const o of this.overlays()) {
      if (!o.visible || !o.data) continue;
      ctx.globalAlpha = o.opacity;
      this.drawBatched(
        ctx,
        o.data.entities,
        this.noLayers,
        view,
        () => o.color,
        () => 1,
      );
    }
    ctx.globalAlpha = 1;
    if (diff) this.drawDiff(ctx, diff, hidden, view);
  }

  /** İşaretlemeler: önce şekiller (kapatılanlar gri, önceki sürümünkiler soluk), çizilen taslak, en üstte numaralar. */
  private drawMarkups(ctx: CanvasRenderingContext2D, view: DxfBox) {
    const markups = this.visibleMarkups();
    const toScreen = (x: number, y: number): [number, number] => {
      const p = this.toScreen({ x, y });
      return [p.x, p.y];
    };
    for (const i of markups) {
      const g = markupGeometry(i);
      if (!g || !i.kind) continue;
      const color = i.isResolved ? '#64748b' : (i.color ?? MARKUP_COLORS[0]);
      ctx.globalAlpha = this.markupVersion(i) !== null ? 0.55 : 1;
      if (i.kind === 'highlight') this.drawHighlight(ctx, g.entities ?? [], color, view);
      else
        drawMarkupShape(
          ctx,
          i.kind,
          g,
          toScreen,
          this.scale,
          color,
          this.background,
          (n) => this.lengthText(n),
          i.text,
        );
    }
    ctx.globalAlpha = 1;
    this.drawDraft(ctx, view, toScreen);
    markups.forEach((i, n) => {
      let p = this.toScreen(i);
      // Metnin başındaki numara yazının üstüne binmez.
      if (i.kind === 'text') p = { x: p.x - 16, y: p.y - 10 };
      const previous = this.markupVersion(i) !== null;
      ctx.beginPath();
      ctx.arc(p.x, p.y, 11, 0, Math.PI * 2);
      ctx.fillStyle = this.badgeColor(i);
      ctx.fill();
      ctx.lineWidth = 2;
      ctx.strokeStyle = '#fff';
      // Önceki sürümün notu kesikli çerçeveyle ayrışır.
      if (previous) ctx.setLineDash([3, 2]);
      ctx.stroke();
      ctx.setLineDash([]);
      ctx.fillStyle = '#fff';
      ctx.font = '600 11px system-ui, sans-serif';
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      ctx.fillText(String(n + 1), p.x, p.y + 0.5);
    });
  }

  /**
   * Kağıt alanı düzeni: kâğıt (zeminden ayrışan sayfa), kağıttaki nesneler ve aralarında, çizim sırasıyla, görünüm
   * pencereleri. Kağıttaki örtüler (antet altındaki maskeler) kâğıt rengiyle doldurulur; pencerelerin içeriğini de örter.
   */
  private drawLayout(
    ctx: CanvasRenderingContext2D,
    l: DxfLayoutData,
    view: DxfBox,
    hidden: Set<string>,
    color: (v: DxfEntity) => string,
    lineWidth: (v: DxfEntity) => number,
    opacity: (v: DxfEntity) => number,
    spanColor: (c: number, v: DxfEntity) => string,
  ) {
    if (l.paper) {
      const a = this.toScreen({ x: l.paper.minX, y: l.paper.maxY });
      const b = this.toScreen({ x: l.paper.maxX, y: l.paper.minY });
      ctx.fillStyle = this.desk;
      ctx.fillRect(0, 0, this.width, this.height);
      ctx.fillStyle = 'rgba(0, 0, 0, 0.22)';
      ctx.fillRect(a.x + 4, a.y + 4, b.x - a.x, b.y - a.y);
      ctx.fillStyle = this.background;
      ctx.fillRect(a.x, a.y, b.x - a.x, b.y - a.y);
    }
    const picked = this.picked();
    const through = picked && picked !== 'none' && picked.space === 'model' ? picked : null;
    this.layoutParts().forEach((entities, i) => {
      this.drawBatched(
        ctx,
        entities,
        hidden,
        view,
        color,
        lineWidth,
        this.background,
        spanColor,
        opacity,
      );
      const vp = l.viewports[i];
      if (vp)
        this.drawViewport(
          ctx,
          l,
          vp,
          view,
          hidden,
          color,
          lineWidth,
          opacity,
          spanColor,
          through?.viewport === i ? [through.entity] : null,
        );
    });
  }

  /**
   * Görünüm penceresi: model, pencerenin sınırına kırpılarak kendi ölçeği ve dönüşüyle çizilir; pencerede dondurulan
   * katmanlar gizlenir. Kesikli çizgilerin desen boyu $PSLTSCALE açıksa kâğıtta sabittir (pencere ölçeğinden
   * bağımsız). <paramref name="highlight"/> bu pencereden seçilen model nesnesidir.
   */
  private drawViewport(
    ctx: CanvasRenderingContext2D,
    l: DxfLayoutData,
    vp: DxfViewport,
    view: DxfBox,
    hidden: Set<string>,
    color: (v: DxfEntity) => string,
    lineWidth: (v: DxfEntity) => number,
    opacity: (v: DxfEntity) => number,
    spanColor: (c: number, v: DxfEntity) => string,
    highlight: DxfEntity[] | null,
  ) {
    const data = this.dxf();
    const box = this.viewportModelBox(vp, view);
    if (!data || !box) return;
    ctx.save();
    ctx.beginPath();
    viewportOutline(vp).forEach(([x, y], i) => {
      const p = this.toScreen({ x, y });
      if (i) ctx.lineTo(p.x, p.y);
      else ctx.moveTo(p.x, p.y);
    });
    ctx.closePath();
    ctx.clip();
    const saved = { center: this.center, scale: this.scale };
    // Pencere merkezinin ekrandaki yeri sabit kalır; model onun çevresinde pencere ölçeğiyle ve dönüşüyle çizilir.
    const c = this.toScreen({ x: vp.center[0], y: vp.center[1] });
    if (vp.twist) {
      ctx.translate(c.x, c.y);
      ctx.rotate((-vp.twist * Math.PI) / 180);
      ctx.translate(-c.x, -c.y);
    }
    const o = this.scale * vp.scale;
    this.center = {
      x: vp.viewCenter[0] - (c.x - this.width / 2) / o,
      y: vp.viewCenter[1] + (c.y - this.height / 2) / o,
    };
    this.scale = o;
    this.linetypeFactor = l.paperLinetypes === false ? 1 : 1 / vp.scale;
    try {
      const frozen = vp.frozenLayers?.length ? new Set([...hidden, ...vp.frozenLayers]) : hidden;
      this.drawBatched(
        ctx,
        data.entities,
        frozen,
        box,
        color,
        lineWidth,
        this.background,
        spanColor,
        opacity,
      );
      if (highlight) this.drawHighlight(ctx, highlight, this.pickColor, box);
    } finally {
      this.center = saved.center;
      this.scale = saved.scale;
      this.linetypeFactor = 1;
      ctx.restore();
    }
  }

  /** Pencerenin ekranda görünen kısmının modeldeki sınır kutusu (dönük pencerede çevreleyen kutu); görünmüyorsa null. */
  private viewportModelBox(vp: DxfViewport, view: DxfBox): DxfBox | null {
    const outline = viewportOutline(vp);
    const minX = Math.max(view.minX, Math.min(...outline.map((p) => p[0])));
    const maxX = Math.min(view.maxX, Math.max(...outline.map((p) => p[0])));
    const minY = Math.max(view.minY, Math.min(...outline.map((p) => p[1])));
    const maxY = Math.min(view.maxY, Math.max(...outline.map((p) => p[1])));
    if (minX >= maxX || minY >= maxY) return null;
    const corners = [
      paperToModel(vp, minX, minY),
      paperToModel(vp, maxX, minY),
      paperToModel(vp, maxX, maxY),
      paperToModel(vp, minX, maxY),
    ];
    return {
      minX: Math.min(...corners.map((p) => p.x)),
      minY: Math.min(...corners.map((p) => p.y)),
      maxX: Math.max(...corners.map((p) => p.x)),
      maxY: Math.max(...corners.map((p) => p.y)),
    };
  }

  /** Üst tuval: yakalanan noktanın işareti (uç kare, orta üçgen, merkez çember, kesişim çarpı) ve türünün adı. */
  private drawOverlay() {
    const t = this.overlayCanvas()?.nativeElement;
    if (!t) return;
    const ctx = t.getContext('2d')!;
    const ratio = devicePixelRatio || 1;
    ctx.setTransform(ratio, 0, 0, ratio, 0, 0);
    ctx.clearRect(0, 0, this.width, this.height);
    const s = this.snap();
    if (!s) return;
    const { x, y } = this.toScreen(s);
    const r = 6;
    const shape = () => {
      ctx.beginPath();
      switch (s.kind) {
        case 'end':
          ctx.rect(x - r, y - r, 2 * r, 2 * r);
          break;
        case 'mid':
          ctx.moveTo(x, y - r);
          ctx.lineTo(x + r, y + r * 0.8);
          ctx.lineTo(x - r, y + r * 0.8);
          ctx.closePath();
          break;
        case 'center':
          ctx.arc(x, y, r, 0, Math.PI * 2);
          break;
        case 'intersection':
          ctx.moveTo(x - r, y - r);
          ctx.lineTo(x + r, y + r);
          ctx.moveTo(x + r, y - r);
          ctx.lineTo(x - r, y + r);
          break;
      }
      ctx.stroke();
    };
    // Zemin renginde hâle, üstte yakalama rengi: her renkte çizimin üzerinde seçilir.
    ctx.strokeStyle = this.background;
    ctx.lineWidth = 4.5;
    shape();
    ctx.strokeStyle = this.dark ? '#facc15' : '#d97706';
    ctx.lineWidth = 2;
    shape();
    const label = SNAP_LABELS[s.kind];
    ctx.font = '600 11px system-ui, sans-serif';
    ctx.textAlign = 'left';
    ctx.textBaseline = 'middle';
    const w = ctx.measureText(label).width + 10;
    ctx.fillStyle = this.dark ? 'rgba(11,18,32,.88)' : 'rgba(255,255,255,.92)';
    ctx.fillRect(x + 10, y + 10, w, 18);
    ctx.fillStyle = this.dark ? '#facc15' : '#b45309';
    ctx.fillText(label, x + 15, y + 19.5);
  }

  /** Yakalama bu araçta çalışıyor mu: mesafe ve alan ölçümünde, çizim işaretlemelerinde. */
  private snapActive() {
    if (!this.snapOn() || this.mode() !== 'dxf' || !this.dxf()) return false;
    const tool = this.tool();
    return (
      tool === 'measure' ||
      tool === 'area' ||
      (tool === 'markup' && SNAPPING_MARKUPS.includes(this.markupKind()))
    );
  }

  /** Ekran noktasının çevresindeki yakalama noktası: açık projede (kapalı katmanlar hariç) ve görünür disiplinlerde. */
  private snapAt(screen: Point): SnapPoint | null {
    if (!this.snapActive()) return null;
    const world = this.toWorld(screen.x, screen.y);
    const sources: SnapSource[] = [];
    const add = (entities: DxfEntity[], hidden?: Set<string>) => {
      let k = this.boxCache.get(entities);
      if (!k) this.boxCache.set(entities, (k = boxes(entities)));
      sources.push({ entities, boxes: k, hidden });
    };
    if (this.inLayout()) {
      // Düzende kağıttaki nesnelere ve pencerede görünen model nesnelerine (kâğıt koordinatına çevrilerek) yakalanır.
      const l = this.layout();
      if (!l) return null;
      add(l.entities, this.hiddenLayers());
      const found = findSnap(sources, world.x, world.y, SNAP_PX / this.scale, this.snapKinds());
      if (found) return found;
      const vp = this.viewportAt(world);
      if (!vp) return null;
      const m = paperToModel(vp, world.x, world.y);
      const frozen = vp.frozenLayers?.length
        ? new Set([...this.hiddenLayers(), ...vp.frozenLayers])
        : this.hiddenLayers();
      sources.length = 0;
      add(this.dxf()!.entities, frozen);
      const s = findSnap(sources, m.x, m.y, SNAP_PX / (this.scale * vp.scale), this.snapKinds());
      if (!s) return null;
      const p = modelToPaper(vp, s.x, s.y);
      return insideViewport(vp, p.x, p.y) ? { ...s, x: p.x, y: p.y } : null;
    }
    if (!this.overlays().length || this.mainStyle().visible)
      add(this.dxf()!.entities, this.hiddenLayers());
    for (const o of this.overlays()) if (o.visible && o.data) add(o.data.entities);
    return findSnap(sources, world.x, world.y, SNAP_PX / this.scale, this.snapKinds());
  }

  /** Yakalanan nokta, yoksa imlecin altındaki nokta (çizim koordinatı). */
  private pointAt(screen: Point): Point {
    const s = this.snapAt(screen);
    return s ? { x: s.x, y: s.y } : this.toWorld(screen.x, screen.y);
  }

  protected toggleSnap() {
    this.snapOn.update((on) => !on);
    this.saveSnap();
    if (!this.snapOn()) this.snap.set(null);
    this.drawOverlay();
  }

  protected toggleSnapKind(kind: SnapKind) {
    const kinds = new Set(this.snapKinds());
    if (kinds.has(kind)) kinds.delete(kind);
    else kinds.add(kind);
    this.snapKinds.set(kinds);
    this.saveSnap();
  }

  private saveSnap() {
    try {
      localStorage.setItem(
        SNAP_STORAGE_KEY,
        JSON.stringify({ on: this.snapOn(), kinds: [...this.snapKinds()] }),
      );
    } catch {
      /* gizli pencere ya da dolu depo: tercih bu oturumla sınırlı kalır */
    }
  }

  /** Nesneyi parlak renkte, kalın ve hafif hâleli çizer (bilgi aracı ve nesne vurgulama işaretlemesi); dolgular yarı saydam. */
  private drawHighlight(
    ctx: CanvasRenderingContext2D,
    entities: DxfEntity[],
    color: string,
    view: DxfBox,
  ) {
    if (!entities.length) return;
    ctx.save();
    ctx.shadowColor = color;
    ctx.shadowBlur = 8;
    this.drawBatched(
      ctx,
      entities,
      new Set(),
      view,
      () => color,
      () => 3,
      undefined,
      undefined,
      (v) => (v.type === 'HATCH' || v.type === 'SOLID' ? 0.45 : 1),
    );
    ctx.restore();
  }

  /** Çizilmekte olan işaretleme; tamamlanmamışsa imleç son nokta sayılır. */
  private drawDraft(
    ctx: CanvasRenderingContext2D,
    view: DxfBox,
    toScreen: (x: number, y: number) => [number, number],
  ) {
    const d = this.draft();
    if (!d) return;
    const color = this.markupColor();
    if (d.kind === 'highlight') return this.drawHighlight(ctx, d.entities ?? [], color, view);
    if (d.kind === 'pin' || d.kind === 'text') {
      const [x, y] = toScreen(d.points[0].x, d.points[0].y);
      ctx.fillStyle = color;
      ctx.beginPath();
      ctx.arc(x, y, 5, 0, Math.PI * 2);
      ctx.fill();
      return;
    }
    const points: [number, number][] = d.points.map((p) => [p.x, p.y]);
    const cursor = this.cursor();
    if (!d.done && cursor && d.kind !== 'freehand') points.push([cursor.x, cursor.y]);
    if (points.length < 2) return;
    ctx.setLineDash(d.done ? [] : [6, 4]);
    drawMarkupShape(ctx, d.kind, { points }, toScreen, this.scale, color, this.background, (n) =>
      this.lengthText(n),
    );
    ctx.setLineDash([]);
  }

  /** Numara rozetinin rengi: kapatılan gri, önceki sürümün notu mavi, değilse işaretlemenin rengi. */
  protected badgeColor(i: Markup) {
    if (i.isResolved) return '#64748b';
    if (this.markupVersion(i) !== null) return '#2563eb';
    return i.color ?? '#ea580c';
  }

  /** Alan ölçümü: çokgen (kapanmamışsa imleçle), köşeler ve ortasında alan. */
  private drawArea(ctx: CanvasRenderingContext2D) {
    const points = this.areaPoints().map((p) => this.toScreen(p));
    if (!points.length) return;
    const closed = this.areaClosed();
    const cursor = this.cursor();
    if (!closed && cursor && this.tool() === 'area') points.push(this.toScreen(cursor));
    const purple = this.dark ? '#a78bfa' : '#7c3aed';
    ctx.beginPath();
    points.forEach((p, i) => (i ? ctx.lineTo(p.x, p.y) : ctx.moveTo(p.x, p.y)));
    if (points.length > 2) {
      ctx.closePath();
      ctx.fillStyle = this.dark ? 'rgba(167, 139, 250, 0.16)' : 'rgba(124, 58, 237, 0.12)';
      ctx.fill();
    }
    ctx.setLineDash(closed ? [] : [6, 4]);
    ctx.strokeStyle = purple;
    ctx.lineWidth = 2;
    ctx.stroke();
    ctx.setLineDash([]);
    // Köşeler; kapatılabilecek durumda ilk köşe büyük çizilir.
    const canClose =
      !closed &&
      points.length > 3 &&
      Math.hypot(points[0].x - points.at(-1)!.x, points[0].y - points.at(-1)!.y) <=
        CLOSE_DISTANCE_PX;
    ctx.fillStyle = purple;
    this.areaPoints().forEach((_, i) => {
      const r = i === 0 && canClose ? 6 : 3;
      ctx.fillRect(points[i].x - r, points[i].y - r, r * 2, r * 2);
    });
    const m = this.areaMeasure();
    if (!m || points.length < 3 || !m.area) return;
    const cx = points.reduce((t, p) => t + p.x, 0) / points.length;
    const cy = points.reduce((t, p) => t + p.y, 0) / points.length;
    const text = this.measuredArea(m, true);
    ctx.font = '600 12px system-ui, sans-serif';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    const w = ctx.measureText(text).width + 10;
    ctx.fillStyle = this.dark ? 'rgba(11,18,32,.85)' : 'rgba(255,255,255,.9)';
    ctx.fillRect(cx - w / 2, cy - 10, w, 20);
    ctx.fillStyle = purple;
    ctx.fillText(text, cx, cy + 0.5);
  }

  /**
   * Farklar, alttan üste: silinenlerin taramaları; değişenler ince (eski hâli soluk; ör. kayan ölçü çizgileri duvar
   * gibi görünmesin); eklenenler kalın; en üstte silinenlerin çizgileri ve yazıları kesik. Silinip aynı yere yeniden
   * çizilen nesnede kırmızı kesikler yeşilin üstünde görünür. Okunamayacak kadar küçük yazıların yeri boyanır
   * (silinenlerinki kesik çerçeve): proje adı gibi değişiklikler uzaktan da fark edilir.
   */
  private drawDiff(
    ctx: CanvasRenderingContext2D,
    f: DxfComparison,
    hidden: Set<string>,
    view: DxfBox,
  ) {
    const shown = this.diffShown();
    const c = this.diffColor;
    const draw = (list: DxfEntity[], color: string, width: number, options: BatchOptions) =>
      this.drawBatched(
        ctx,
        list,
        hidden,
        view,
        () => color,
        () => width,
        undefined,
        undefined,
        undefined,
        options,
      );
    if (shown.deleted) draw(f.deleted, c.deleted, 2.2, { part: 'fills' });
    if (shown.changed) {
      ctx.globalAlpha = 0.4;
      draw(f.changedBefore, c.changed, 1, { smallText: true });
      ctx.globalAlpha = 1;
      draw(f.changed, c.changed, 1.2, { smallText: true });
    }
    if (shown.added) draw(f.added, c.added, 2.2, { smallText: true });
    if (shown.deleted)
      draw(f.deleted, c.deleted, 1.6, { part: 'lines', dash: '6,4', smallText: true });

    // Seçili değişiklik alanı kesikli çerçeveyle gösterilir.
    const area = f.areas[this.areaIndex()];
    if (area) {
      const a = this.toScreen({ x: area.minX, y: area.maxY });
      const b = this.toScreen({ x: area.maxX, y: area.minY });
      ctx.setLineDash([6, 4]);
      ctx.strokeStyle = this.dark ? '#93c5fd' : '#2563eb';
      ctx.lineWidth = 1.5;
      ctx.strokeRect(a.x - 8, a.y - 8, b.x - a.x + 16, b.y - a.y + 16);
      ctx.setLineDash([]);
    }
  }

  /** Ekrandaki dünya alanı. */
  private visibleBox(): DxfBox {
    const a = this.toWorld(0, this.height);
    const b = this.toWorld(this.width, 0);
    return { minX: a.x, minY: a.y, maxX: b.x, maxY: b.y };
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
  private drawBatched(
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
    let k = this.boxCache.get(entities);
    if (!k) this.boxCache.set(entities, (k = boxes(entities)));
    const o = this.scale,
      mx = this.center.x,
      my = this.center.y,
      w2 = this.width / 2,
      h2 = this.height / 2;
    const halfPixel = 0.5 / o;
    // Çizim sırası: nesneler sıralı katmanlara yerleşir, her katman toplu çizilir (bkz. DrawOrder). Dolguların
    // anahtarları (renk, opaklık, dolgu kuralı) sayıya çevrilir: aynı anahtarlı dolgular aynı katmanda birleşebilir.
    const groups: DrawGroup[] = [];
    const order = new DrawOrder(this.width, this.height);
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
    const lt = this.linetypes();
    const dashes = new Map<string, { dash: string; complex: ComplexPattern | null }>();
    const linetypeOf = (v: DxfEntity, j: number) => {
      const name = v.linetype ?? lt.layers.get(v.layer);
      const p = name ? lt.patterns.get(name.toLowerCase()) : undefined;
      if (!name || !p) return null;
      const scale = (v.linetypeScale ?? 1) * lt.scale * this.linetypeFactor;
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
      const rect = [-c.margin, -c.margin, this.width + c.margin, this.height + c.margin];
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
        this.drawGroup(ctx, entities, group, color, opacity, spanColor, options);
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
  private drawGroup(
    ctx: CanvasRenderingContext2D,
    entities: DxfEntity[],
    { fills, gradients, paths, onTop, patterns, labels }: DrawGroup,
    color: (v: DxfEntity) => string,
    opacity: (v: DxfEntity) => number,
    spanColor?: (color: number, v: DxfEntity) => string,
    options: BatchOptions = {},
  ) {
    const o = this.scale,
      mx = this.center.x,
      my = this.center.y,
      w2 = this.width / 2,
      h2 = this.height / 2;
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

  // ---------------- Parçalı yükleme ----------------
  private scheduleViewLoad() {
    if (!this.dxf()?.chunked && !this.overlays().some((o) => o.visible && o.data?.chunked)) return;
    clearTimeout(this.viewTimer);
    this.viewTimer = setTimeout(() => this.loadView(), 200);
  }

  /**
   * Büyük çizimlerde ekrandaki alanı (her yönde yarım ekran payla) ekran ölçeğine uygun ayrıntıda ister: açık proje ve
   * görünür disiplinler için ayrı ayrı.
   */
  private async loadView() {
    let g = this.visibleBox();
    let pixel = 1 / this.scale;
    const main = this.dxf();
    if (this.inLayout()) {
      // Düzende modelin, ekranda görünen pencerelerin gösterdiği alanı (birleşimi) en büyük pencere ölçeğinin
      // ayrıntısında istenir; disiplinler düzende çizilmez.
      const l = this.layout();
      if (!l || !main?.chunked) return;
      let box: DxfBox | null = null;
      let scale = 0;
      for (const vp of l.viewports) {
        const b = this.viewportModelBox(vp, g);
        if (!b) continue;
        box = box
          ? {
              minX: Math.min(box.minX, b.minX),
              minY: Math.min(box.minY, b.minY),
              maxX: Math.max(box.maxX, b.maxX),
              maxY: Math.max(box.maxY, b.maxY),
            }
          : b;
        scale = Math.max(scale, vp.scale);
      }
      if (!box) return;
      g = box;
      pixel = 1 / (this.scale * scale);
    }
    const w = g.maxX - g.minX,
      h = g.maxY - g.minY;
    const request = {
      minX: g.minX - w / 2,
      minY: g.minY - h / 2,
      maxX: g.maxX + w / 2,
      maxY: g.maxY + h / 2,
      pixel,
    };
    const jobs: Promise<void>[] = [];
    if (main?.chunked)
      jobs.push(
        this.loadArea(main.fileId, g, request, (r) => {
          this.dxf.set({ ...this.dxf()!, entities: r.entities });
          this.viewInfo.set({ shown: r.entities.length, total: r.total, simplified: r.simplified });
        }),
      );
    if (!this.inLayout())
      for (const o of this.overlays())
        if (o.visible && o.data?.chunked)
          jobs.push(
            this.loadArea(o.file.id, g, request, (r) =>
              this.setOverlayEntities(o.file.id, r.entities),
            ),
          );
    await Promise.all(jobs);
  }

  /**
   * Bir dosyanın görünür alanını ister. Yüklenen alan görünümü kapsıyorsa ve yakınlaşınca eksik ayrıntı yoksa yeniden
   * istenmez; bu arada aynı dosya için yeni bir istek başladıysa eski yanıt atılır.
   */
  private async loadArea(
    fileId: number,
    g: DxfBox,
    request: DxfBox & { pixel: number },
    apply: (r: DxfViewResponse) => void,
  ) {
    const previous = this.loadedArea.get(fileId);
    if (
      previous &&
      contains(previous.box, g) &&
      !(previous.simplified && request.pixel < previous.pixel * 0.6)
    )
      return;
    const order = (this.requestSeq.get(fileId) ?? 0) + 1;
    this.requestSeq.set(fileId, order);
    this.viewLoading.set(++this.loads > 0);
    try {
      const r = await this.api.dxfEntities(fileId, request);
      if (this.requestSeq.get(fileId) !== order) return;
      apply(r);
      this.loadedArea.set(fileId, { box: request, pixel: request.pixel, simplified: r.simplified });
      this.draw();
    } catch (e) {
      this.message.error(errorMessage(e));
    } finally {
      this.viewLoading.set(--this.loads > 0);
    }
  }

  // ---------------- Disiplinler ----------------
  protected disciplineName(f: ProjectFile) {
    return this.typeNames().get(f.discipline) ?? f.discipline;
  }

  /** Belge türünün disiplin rengi; aynı renk başka bir açık disiplinde kullanılıyorsa ek renklerden biri. */
  protected disciplineColor(f: ProjectFile): string {
    const own = DISCIPLINE_COLORS[this.dark ? 'dark' : 'light'][f.discipline];
    const existing = this.overlays().find((o) => o.file.id === f.id);
    if (existing) return existing.color;
    const used = new Set([
      ...this.overlays().map((o) => o.color),
      ...(f.id === this.file()?.id ? [] : [this.disciplineColor(this.file()!)]),
    ]);
    return own && !used.has(own)
      ? own
      : (EXTRA_DISCIPLINE_COLORS.find((c) => !used.has(c)) ?? EXTRA_DISCIPLINE_COLORS[0]);
  }

  private updateOverlay(id: number, change: Partial<Overlay>) {
    this.overlays.update((l) => l.map((o) => (o.file.id === id ? { ...o, ...change } : o)));
  }

  /** Disiplinin görünür varlıkları; örtüler (WIPEOUT) çıkarılır, disiplin katmanında anlamları yoktur. */
  private setOverlayEntities(id: number, entities: DxfEntity[]) {
    const o = this.overlays().find((x) => x.file.id === id);
    if (!o?.data) return;
    this.updateOverlay(id, {
      data: { ...o.data, entities: entities.filter((v) => v.type !== 'WIPEOUT') },
    });
  }

  /** Disiplini açık projenin üzerine ekler (EPYS-0017): çizimini yükler, koordinat ve birim uyumunu denetler. */
  protected async addOverlay(id: number) {
    const file = this.allFiles().find((x) => x.id === id);
    if (!file || this.overlays().some((o) => o.file.id === id)) return;
    const color = this.disciplineColor(file);
    this.overlays.update((l) => [
      ...l,
      { file, data: null, color, opacity: 0.85, visible: true, loading: true },
    ]);
    try {
      const data = await this.api.dxf(id);
      void this.loadFonts(id);
      this.updateOverlay(id, {
        data: { ...data, entities: data.entities.filter((v) => v.type !== 'WIPEOUT') },
        loading: false,
        warning: this.alignmentWarning(data),
      });
      if (data.chunked) await this.loadView();
      this.draw();
    } catch (e) {
      this.updateOverlay(id, { loading: false, error: errorMessage(e) });
    }
  }

  /** Disiplin çizimi açık projeyle aynı koordinat sisteminde mi: sınırlar kesişmeli, birimler aynı olmalı. */
  private alignmentWarning(other: DxfData): string | undefined {
    const main = this.dxf();
    const a = main?.bounds,
      b = other.bounds;
    const units: Record<number, string> = { 1: 'inç', 4: 'mm', 5: 'cm', 6: 'm' };
    if (main?.unit != null && other.unit != null && main.unit !== other.unit)
      return `Çizim birimi farklı (${units[other.unit] ?? other.unit}; açık proje ${units[main.unit] ?? main.unit}); çizimler üst üste oturmayabilir.`;
    if (a && b && (b.minX > a.maxX || b.maxX < a.minX || b.minY > a.maxY || b.maxY < a.minY))
      return 'Çizim açık projeyle aynı yerde değil; koordinat sistemi ya da orijin farklı olabilir.';
    return undefined;
  }

  protected removeOverlay(id: number) {
    this.overlays.update((l) => l.filter((o) => o.file.id !== id));
    this.loadedArea.delete(id);
    if (this.markupTarget() === id) this.markupTarget.set(null);
    if (!this.overlays().length)
      this.mainStyle.set({ visible: true, opacity: 1, ownColors: false });
    this.draw();
  }

  protected setOverlay(id: number, change: Partial<Overlay>) {
    this.updateOverlay(id, change);
    if (change.visible) this.scheduleViewLoad();
    if (change.visible === false && this.markupTarget() === id) this.markupTarget.set(null);
    this.draw();
  }

  protected setMain(change: Partial<{ visible: boolean; opacity: number; ownColors: boolean }>) {
    this.mainStyle.update((m) => ({ ...m, ...change }));
    this.draw();
  }

  /** Disiplinin çizimine gider (koordinatları farklıysa da görülebilsin). */
  protected fitOverlay(o: Overlay) {
    if (o.data?.bounds) {
      this.selectedRegion.set(null);
      this.fitTo(o.data.bounds);
    }
  }

  /** İşaretlemenin ait olabileceği disiplinler: açık proje ve görünür, yüklenmiş disiplinler. */
  protected readonly markupTargets = computed(() => {
    const d = this.file();
    if (!d) return [];
    return [
      d,
      ...this.overlays()
        .filter((o) => o.visible && o.data)
        .map((o) => o.file),
    ];
  });

  /** İşaretleme başka bir disipline aitse o disiplinin kısa adı ve rengi (listede gösterilir). */
  protected markupDiscipline(i: Markup): { code: string; color: string } | null {
    const o = this.overlays().find((x) => x.file.id === i.fileId);
    return o ? { code: o.file.discipline, color: o.color } : null;
  }

  // ---------------- Etkileşim ----------------
  private position(ev: MouseEvent): Point {
    const r = (ev.currentTarget as HTMLElement).getBoundingClientRect();
    return { x: ev.clientX - r.left, y: ev.clientY - r.top };
  }

  protected onWheel(ev: WheelEvent) {
    ev.preventDefault();
    const k = this.position(ev);
    const before = this.toWorld(k.x, k.y);
    this.scale *= ev.deltaY < 0 ? 1.15 : 1 / 1.15;
    // İmlecin altındaki dünya noktası sabit kalacak şekilde merkez kaydırılır.
    this.center = {
      x: before.x - (k.x - this.width / 2) / this.scale,
      y: before.y + (k.y - this.height / 2) / this.scale,
    };
    this.draw();
  }

  protected pressed(ev: MouseEvent) {
    if (ev.button !== 0) return;
    // Serbest çizim sürüklemeyle yapılır; bu araçta sürükleme çizimi kaydırmaz.
    if (this.tool() === 'markup' && this.markupKind() === 'freehand' && !this.noteDraft()) {
      const k = this.position(ev);
      this.freehand = true;
      this.draft.set({ kind: 'freehand', points: [this.toWorld(k.x, k.y)], done: false });
      return;
    }
    this.drag = { x: ev.clientX, y: ev.clientY, onPointerMove: false };
  }

  protected onPointerMove(ev: MouseEvent) {
    const k = this.position(ev);
    // Kaydırırken ve serbest çizimde yakalama yok.
    const panning = !!this.drag?.onPointerMove || this.freehand;
    const snapped = panning ? null : this.snapAt(k);
    const changed =
      (snapped?.x ?? NaN) !== (this.snap()?.x ?? NaN) ||
      (snapped?.y ?? NaN) !== (this.snap()?.y ?? NaN);
    this.snap.set(snapped);
    this.cursor.set(snapped ? { x: snapped.x, y: snapped.y } : this.toWorld(k.x, k.y));
    const d = this.draft();
    if (this.freehand && d) {
      // Ekranda 3 pikselden yakın noktalar eklenmez.
      if ((ev.buttons & 1) === 1 && Math.hypot(...this.screenDelta(d.points.at(-1)!, k)) >= 3) {
        d.points.push(this.toWorld(k.x, k.y));
        this.draw();
      }
      return;
    }
    let redraw =
      (this.tool() === 'measure' && !!this.measurement() && !this.measurement()!.b) ||
      (this.tool() === 'area' && this.areaPoints().length > 0 && !this.areaClosed()) ||
      (this.tool() === 'markup' && !!d && !d.done);
    if (this.drag && (ev.buttons & 1) === 1) {
      const dx = ev.clientX - this.drag.x;
      const dy = ev.clientY - this.drag.y;
      if (Math.abs(dx) + Math.abs(dy) > 3) this.drag.onPointerMove = true;
      if (this.drag.onPointerMove) {
        this.center = { x: this.center.x - dx / this.scale, y: this.center.y + dy / this.scale };
        this.drag.x = ev.clientX;
        this.drag.y = ev.clientY;
        redraw = true;
      }
    }
    // Yalnızca imleç koordinatı değiştiyse çizim yeniden çizilmez; yakalama işareti üst tuvalde yenilenir.
    if (redraw) this.draw();
    else if (changed) this.drawOverlay();
  }

  protected dropped(ev: MouseEvent) {
    if (this.freehand) {
      this.freehand = false;
      if ((this.draft()?.points.length ?? 0) >= 2) this.completeDraft(this.position(ev));
      else this.draft.set(null);
      this.draw();
      return;
    }
    const clickEvent = this.drag && !this.drag.onPointerMove;
    this.drag = null;
    if (!clickEvent) return;
    const k = this.position(ev);
    // Ölçüm ve çizim işaretlemesinde tıklanan nokta, yakalama açıksa yakalanan noktadır.
    const d = this.pointAt(k);
    if (this.tool() === 'measure') {
      const o = this.measurement();
      this.measurement.set(!o || o.b ? { a: d, b: null } : { a: o.a, b: d });
    } else if (this.tool() === 'area') {
      const points = this.areaPoints();
      if (this.areaClosed()) {
        // Ölçülmüş şekilden sonraki tıklama yeni ölçüme başlar.
        this.areaClosed.set(false);
        this.areaPoints.set([d]);
      } else if (
        points.length >= 3 &&
        Math.hypot(...this.screenDelta(points[0], k)) <= CLOSE_DISTANCE_PX
      )
        this.areaClosed.set(true);
      else this.areaPoints.set([...points, d]);
    } else if (this.tool() === 'info') {
      void this.pickAt(d);
    } else if (this.tool() === 'markup') {
      this.markupClick(d, k);
    }
    this.draw();
  }

  /** İşaretleme aracında tıklama: not ve metin tek noktayla, iki noktalı araçlar ikinci noktayla tamamlanır. */
  private markupClick(world: Point, screen: Point) {
    if (this.noteDraft()) return;
    const kind = this.markupKind();
    if (kind === 'pin' || kind === 'text') {
      this.draft.set({ kind, points: [world], done: false });
      this.completeDraft(screen);
      return;
    }
    if (kind === 'highlight') {
      void this.pickForHighlight(world, screen);
      return;
    }
    if (kind === 'freehand') return;
    const d = this.draft();
    const continuing = d && !d.done && d.kind === kind;
    // Aynı yere ikinci tıklama (ör. çift tıklamanın ilki) nokta eklemez.
    if (continuing && Math.hypot(...this.screenDelta(d.points.at(-1)!, screen)) < 3) return;
    const points = continuing ? [...d.points, world] : [world];
    this.draft.set({ kind, points, done: false });
    if (TWO_POINT_KINDS.includes(kind) && points.length === 2) this.completeDraft(screen);
  }

  /** Taslak tamamlandı: not kutusu açılır (ekranın dışına taşmayacak yerde). */
  private completeDraft(screen: Point) {
    const d = this.draft();
    if (!d) return;
    this.draft.set({ ...d, done: true });
    this.noteText = '';
    this.noteDraft.set({
      world: d.points[0],
      screen: {
        x: Math.max(0, Math.min(screen.x, this.width - 290)),
        y: Math.max(0, Math.min(screen.y, this.height - 170)),
      },
    });
  }

  /** Nesne vurgulama: tıklanan nesne sunucuda bulunur, kopyası işaretlemenin şekli olur. */
  private async pickForHighlight(world: Point, screen: Point) {
    const d = this.file();
    if (!d) return;
    try {
      const r = await this.api.pickEntity(d.id, {
        x: world.x,
        y: world.y,
        tolerance: PICK_TOLERANCE_PX / this.scale,
        hiddenLayers: [...this.hiddenLayers()],
      });
      if (!r) {
        this.message.error('Tıklanan yerde vurgulanacak nesne yok.');
        return;
      }
      const [x, y] = r.entity.points[0];
      this.draft.set({ kind: 'highlight', points: [{ x, y }], entities: [r.entity], done: false });
      this.completeDraft(screen);
      this.draw();
    } catch (e) {
      this.message.error(errorMessage(e));
    }
  }

  protected selectMarkupKind(kind: MarkupKind) {
    this.markupKind.set(kind);
    this.cancelNote();
  }

  protected cancelNote() {
    this.noteDraft.set(null);
    this.draft.set(null);
    this.freehand = false;
    this.draw();
  }

  /** Çift tıklama: alan ölçümünü kapatır ya da çoklu çizgiyi bitirir (çift tıklamanın eklediği yinelenen köşe atılır). */
  protected onDoubleClick() {
    if (this.tool() === 'area') return this.closeArea();
    const d = this.draft();
    if (this.tool() !== 'markup' || d?.kind !== 'polyline' || d.done) return;
    this.finishPolyline();
  }

  private finishPolyline() {
    const d = this.draft();
    if (!d || d.points.length < 2) return;
    const last = this.toScreen(d.points.at(-1)!);
    this.completeDraft(last);
    this.draw();
  }

  protected selectTool(a: Tool) {
    this.tool.set(a);
    this.draft.set(null);
    this.measurement.set(null);
    this.areaPoints.set([]);
    this.areaClosed.set(false);
    if (a !== 'info') this.picked.set(null);
    this.noteDraft.set(null);
    this.draw();
  }

  private screenDelta(world: Point, screen: Point): [number, number] {
    const p = this.toScreen(world);
    return [p.x - screen.x, p.y - screen.y];
  }

  /** Çift tıklama alan ölçümünü kapatır (çift tıklamanın eklediği yinelenen köşe atılır). */
  protected closeArea() {
    if (this.tool() !== 'area' || this.areaClosed()) return;
    const points = [...this.areaPoints()];
    while (
      points.length > 1 &&
      Math.hypot(...this.screenDelta(points.at(-1)!, this.toScreen(points.at(-2)!))) < 4
    )
      points.pop();
    this.areaPoints.set(points);
    if (points.length >= 3) this.areaClosed.set(true);
    this.draw();
  }

  /** Tıklanan noktadaki nesneyi sunucudan ister; bu arada yeni bir tıklama olduysa eski yanıt atılır. */
  private async pickAt(p: Point) {
    const d = this.file();
    if (!d) return;
    const order = ++this.pickSeq;
    const space = this.space();
    try {
      const r = await this.api.pickEntity(d.id, {
        x: p.x,
        y: p.y,
        tolerance: PICK_TOLERANCE_PX / this.scale,
        hiddenLayers: [...this.hiddenLayers()],
        layout: space ?? undefined,
      });
      if (order !== this.pickSeq || space !== this.space()) return;
      this.picked.set(r ?? 'none');
      this.draw();
    } catch (e) {
      this.message.error(errorMessage(e));
    }
  }

  protected clearPick() {
    this.pickSeq++;
    this.picked.set(null);
    this.draw();
  }

  /** Esc ölçümü, seçimi ve not taslağını temizler; alan ölçümünde Geri son köşeyi siler, Enter şekli kapatır. */
  protected onKey(ev: KeyboardEvent) {
    if ((ev.target as HTMLElement | null)?.closest?.('input, textarea, select, [contenteditable]'))
      return;
    if (this.mode() !== 'dxf' || !this.dxf()) return;
    if (ev.key === 'F3') {
      // AutoCAD'deki gibi F3 nesneye yakalamayı açar ya da kapatır (tarayıcının "sonrakini bul"u yerine).
      ev.preventDefault();
      this.toggleSnap();
      return;
    }
    if (ev.key === 'Escape') {
      this.measurement.set(null);
      this.areaPoints.set([]);
      this.areaClosed.set(false);
      this.cancelNote();
      this.clearPick();
    } else if (
      this.tool() === 'markup' &&
      this.draft()?.kind === 'polyline' &&
      !this.draft()!.done
    ) {
      if (ev.key === 'Backspace') {
        ev.preventDefault();
        const d = this.draft()!;
        this.draft.set(d.points.length > 1 ? { ...d, points: d.points.slice(0, -1) } : null);
        this.draw();
      } else if (ev.key === 'Enter') this.finishPolyline();
    } else if (this.tool() === 'area' && !this.areaClosed()) {
      if (ev.key === 'Backspace' && this.areaPoints().length) {
        ev.preventDefault();
        this.areaPoints.update((l) => l.slice(0, -1));
        this.draw();
      } else if (ev.key === 'Enter' && this.areaPoints().length >= 3) {
        this.areaClosed.set(true);
        this.draw();
      }
    }
  }

  /** Tam ekran (REQ-M05-21): çizim alanı yan paneliyle birlikte; Esc ile de çıkılır. */
  protected async toggleFullscreen() {
    try {
      if (document.fullscreenElement) await document.exitFullscreen();
      else await this.layoutRef()?.nativeElement.requestFullscreen();
    } catch {
      this.message.error('Tarayıcı tam ekrana geçmeye izin vermedi.');
    }
  }

  protected onFullscreenChange() {
    this.fullscreen.set(
      !!document.fullscreenElement &&
        document.fullscreenElement === this.layoutRef()?.nativeElement,
    );
  }

  protected rgbText(color: number) {
    const v = color - TRUE_COLOR;
    return `RGB ${(v >> 16) & 255}, ${(v >> 8) & 255}, ${v & 255}`;
  }

  /** Uzunluk, çizim biriminde. */
  protected lengthText(n: number) {
    return `${numberText(n)} ${this.unitName()}`;
  }

  /**
   * Alan: çizim birimi mm, cm ya da m ise metrekare (mm ve cm'de birimin karesi de yanında); başka birimde birimin
   * karesi. <paramref name="short"/> çizim üzerindeki etiket için yalnızca ilk değer.
   */
  protected areaText(a: number, short = false) {
    const perSquareMeter = ({ 4: 1e6, 5: 1e4, 6: 1 } as Record<number, number>)[
      this.dxf()?.unit ?? 6
    ];
    if (!perSquareMeter) return `${numberText(a)} ${this.unitName()}²`;
    const meters = `${numberText(a / perSquareMeter)} m²`;
    return perSquareMeter === 1 || short
      ? meters
      : `${meters} (${numberText(a, 0)} ${this.unitName()}²)`;
  }

  /** Uzunluk, düzenin kağıt biriminde (mm ya da inç). */
  protected paperLengthText(n: number) {
    return `${numberText(n)} ${this.paperUnit()}`;
  }

  /** Alan, düzenin kağıt biriminin karesinde. */
  protected paperAreaText(a: number) {
    return `${numberText(a)} ${this.paperUnit()}²`;
  }

  protected toggleLayer(name: string) {
    const s = new Set(this.hiddenLayers());
    if (s.has(name)) s.delete(name);
    else s.add(name);
    this.hiddenLayers.set(s);
    this.draw();
  }

  protected allLayers(show: boolean) {
    this.hiddenLayers.set(show ? new Set() : new Set(this.dxf()?.layers.map((k) => k.name)));
    this.draw();
  }

  protected layerColor(color: number) {
    return screenColor(color, this.dark) ?? '#6b7280';
  }

  protected async compare(id: number | null) {
    this.comparisonId = id;
    this.diff.set(null);
    this.areaIndex.set(-1);
    this.draw();
    const d = this.file();
    if (!id || !d) return;
    this.comparing.set(true);
    try {
      void this.loadFonts(id);
      const f = await this.api.compare(d.id, id);
      // Bu arada başka bir sürüm seçildiyse yanıt atılır.
      if (this.comparisonId !== id) return;
      this.diff.set(f);
    } catch (e) {
      if (this.comparisonId === id) this.comparisonId = null;
      this.message.error(errorMessage(e));
    } finally {
      this.comparing.set(false);
    }
    this.draw();
  }

  protected changeCount(f: DxfComparison) {
    return f.summary.added + f.summary.deleted + f.summary.changed;
  }

  protected toggleDiff(kind: ChangeKind) {
    this.diffShown.update((s) => ({ ...s, [kind]: !s[kind] }));
    this.draw();
  }

  /** Değişiklik alanına gider; küçük alanlar (tek bir yazı gibi) çevresi görünecek kadar genişletilir. */
  protected goToArea(i: number) {
    const f = this.diff();
    const area = f?.areas[i];
    if (!f || !area) return;
    this.toModel();
    this.areaIndex.set(i);
    const b = this.dxf()?.bounds;
    const least = b ? Math.max(b.maxX - b.minX, b.maxY - b.minY) * 0.02 : 0;
    const cx = (area.minX + area.maxX) / 2,
      cy = (area.minY + area.maxY) / 2;
    const w = Math.max(area.maxX - area.minX, least) * 0.65,
      h = Math.max(area.maxY - area.minY, least) * 0.65;
    this.selectedRegion.set(null);
    this.fitTo({ minX: cx - w, minY: cy - h, maxX: cx + w, maxY: cy + h });
  }

  protected nextArea(step: number) {
    const n = this.diff()?.areas.length ?? 0;
    if (n)
      this.goToArea(
        ((((this.areaIndex() < 0 && step < 0 ? 0 : this.areaIndex()) + step) % n) + n) % n,
      );
  }

  protected withoutGeometryText(f: DxfComparison) {
    return f.withoutGeometryTypes.map((t) => `${t.type} ${t.count}`).join(', ');
  }

  /** Nota gider: şekil ekranda küçükse ya da not iğnesiyse ortalanır, büyükse çevresiyle birlikte sığdırılır. */
  protected goToMarkup(i: Markup) {
    if (this.mode() === 'pdf') return;
    this.toModel();
    const g = markupGeometry(i);
    const box = g && i.kind ? geometryBounds(i.kind, g) : null;
    if (box && Math.max(box.maxX - box.minX, box.maxY - box.minY) * this.scale > 40) {
      const w = (box.maxX - box.minX) * 0.3,
        h = (box.maxY - box.minY) * 0.3;
      this.selectedRegion.set(null);
      this.fitTo({
        minX: box.minX - w,
        minY: box.minY - h,
        maxX: box.maxX + w,
        maxY: box.maxY + h,
      });
      return;
    }
    this.center = { x: i.x, y: i.y };
    this.draw();
  }

  // ---------------- İşaretlemeler ----------------
  /** Not iğnesi ve metin notsuz olamaz; öteki araçlarda not isteğe bağlıdır. */
  protected noteRequired() {
    const kind = this.mode() === 'pdf' ? 'pin' : (this.draft()?.kind ?? 'pin');
    return kind === 'pin' || kind === 'text';
  }

  protected notePlaceholder() {
    const kind = this.draft()?.kind ?? 'pin';
    if (kind === 'pin') return 'Not yazın…';
    if (kind === 'text') return 'Çizime yazılacak metin…';
    return `${MARKUP_LABELS[kind]} için not (isteğe bağlı)…`;
  }

  /** İşaretlemeyi ve notunu kaydeder (EPYS-0018); orijinal dosya değişmez. */
  protected async saveNote() {
    const d = this.file();
    if (!d || this.saving()) return;
    const text = this.noteText.trim();
    const pdf = this.mode() === 'pdf';
    const draft = pdf ? null : this.draft();
    const kind: MarkupKind = draft?.kind ?? 'pin';
    if (this.noteRequired() && !text) return;
    const anchor = draft?.points[0] ?? this.noteDraft()?.world ?? { x: 0, y: 0 };
    const shape =
      kind === 'pin' || !draft
        ? undefined
        : JSON.stringify(
            kind === 'highlight'
              ? { entity: draft.entities?.[0] }
              : {
                  points: draft.points.map((p) => [p.x, p.y]),
                  ...(kind === 'text' ? { height: MARKUP_TEXT_PX / this.scale } : {}),
                },
          );
    // Disiplinler üst üste açıkken işaretleme seçilen disiplinin dosyasına kaydedilir (EPYS-0018).
    const target = pdf
      ? d.id
      : (this.markupTargets().find((f) => f.id === this.markupTarget())?.id ?? d.id);
    this.saving.set(true);
    try {
      const fresh = await this.api.addMarkup(target, {
        x: anchor.x,
        y: anchor.y,
        page: pdf ? this.pdfPage : 1,
        space: this.mode(),
        text,
        ...(kind === 'pin' ? {} : { kind, shape, color: this.markupColor() }),
      });
      this.allMarkups.update((l) => [...l, fresh]);
      this.noteDraft.set(null);
      this.draft.set(null);
      this.noteText = '';
      this.message.success(`${MARKUP_LABELS[kind]} eklendi.`);
      this.draw();
    } catch (e) {
      this.message.error(this.saveError(e));
    } finally {
      this.saving.set(false);
    }
  }

  /** Bağlantı ya da sunucu hatasında belgedeki ileti (EPYS-0018); doğrulama hatasında sunucunun nedeni. */
  private saveError(e: unknown) {
    return e instanceof HttpErrorResponse && (e.status === 0 || e.status >= 500)
      ? 'İşaretleme kaydedilemedi, lütfen tekrar deneyiniz.'
      : errorMessage(e);
  }

  private replaceMarkup(g: Markup) {
    this.allMarkups.update((l) => l.map((x) => (x.id === g.id ? g : x)));
    this.draw();
  }

  /** Notu kapatır ya da yeniden açar. */
  protected async toggleResolved(i: Markup) {
    try {
      this.replaceMarkup(await this.api.resolveMarkup(i.id, !i.isResolved));
    } catch (e) {
      this.message.error(errorMessage(e));
    }
  }

  protected startResponse(i: Markup) {
    this.responseText = i.response ?? '';
    this.responding.set(i.id);
  }

  /** Nota açıklama (REQ-M05-31). */
  protected async saveResponse(i: Markup) {
    try {
      this.replaceMarkup(await this.api.respondMarkup(i.id, this.responseText.trim()));
      this.responding.set(null);
      this.message.success('Açıklama kaydedildi.');
    } catch (e) {
      this.message.error(this.saveError(e));
    }
  }

  /** Açıklama yazılmamış ve kapatılmamış işaretleme silinebilir (yazışma kaybolmasın). */
  protected canDelete(i: Markup) {
    return !i.response && !i.isResolved;
  }

  protected async deleteMarkup(i: Markup) {
    if (!confirm('İşaretleme silinsin mi?')) return;
    try {
      await this.api.deleteMarkup(i.id);
      this.allMarkups.update((l) => l.filter((x) => x.id !== i.id));
      this.draw();
    } catch (e) {
      this.message.error(errorMessage(e));
    }
  }

  protected async download() {
    const d = this.file();
    if (!d) return;
    try {
      download(await this.api.fileContent(d.id), d.fileName);
    } catch (e) {
      this.message.error(errorMessage(e));
    }
  }

  /** PDF'ten çıkarılan gömülü DXF'i indirir (CAD programında açmak için). */
  protected async downloadDxf() {
    const d = this.file();
    if (!d?.embeddedDxfName) return;
    try {
      download(await this.api.embeddedDxf(d.id), d.embeddedDxfName);
    } catch (e) {
      this.message.error(errorMessage(e));
    }
  }

  protected markerNo(i: Markup) {
    return this.visibleMarkups().indexOf(i) + 1;
  }

  /** Not önceki bir sürüme bırakılmışsa o sürümün numarası; bu sürümün notuysa null. */
  protected markupVersion(i: Markup): number | null {
    if (i.fileId === this.file()?.id) return null;
    return this.versions().find((x) => x.id === i.fileId)?.version ?? null;
  }
}
