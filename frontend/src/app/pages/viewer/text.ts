import { DxfEntity, DxfFonts, DxfTextSpan } from '../../core/models';
import { tv } from './texts';

/** MTEXT satır aralığı: taban çizgileri arasında yazı yüksekliğinin 5/3'ü (AutoCAD varsayılanı). */
export const LINE_SPACING = 5 / 3;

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
export function textFont(v: FontChoice): TextFont {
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
export const fontAt = (f: TextFont, capPx: number) => `${f.prefix}${capPx / f.cap}px ${f.family}`;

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
export const shxFace = (font?: string | null) =>
  font ? shxFaces.get(font.toLowerCase()) : undefined;

/** Sunucudan gelen SHX harflerini ekler (başka çizimlerden gelenlerle birleşir). */
export function addShxFonts(r: DxfFonts) {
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
export function fontLabel(font?: string | null): string {
  if (!font) return tv('fontDefault');
  const face = shxFace(font);
  if (!face) return /\.shx$/i.test(font) ? tv('fontMissing', { font }) : font;
  return face.file ? tv('fontSubstitute', { font, file: face.file }) : font;
}

/** Yazının genişliği, büyük harf yüksekliği 1 iken (genişlik çarpanı ve harf aralığı hariç). */
export function textWidth(text: string, v: FontChoice): number {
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
export function writeText(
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
export function textLines(v: DxfEntity): string[] {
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
export const laidOut = (v: DxfEntity) => !!(v.alignment || v.paragraphs || v.spans);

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
export function textLayout(v: DxfEntity): TextLayout {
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
export function drawRun(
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
 * Yazı bloğu, bağlantı noktasına göre ve döndürülmeden önce (çizim birimi): en uzun satır genişliğinde (tahmin),
 * satır sayısı kadar yüksek. Yerleştirilen yazının bloğu yerleşimindeki sütun kutusudur. Ters yazı bağlantı
 * noktasının öbür yanına uzanır.
 */
export function textBlock(v: DxfEntity): {
  left: number;
  bottom: number;
  width: number;
  height: number;
} {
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
export function drawTextBlock(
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
