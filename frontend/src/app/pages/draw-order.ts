/**
 * Çizim sırası (AutoCAD'deki gibi): nesneler dosyadaki sırayla (SORTENTSTABLE ile düzenlenmiş) üst üste çizilir;
 * sonra gelen dolgu, altında kalan çizgileri ve yazıları örter. Görüntüleyici hız için nesneleri renk ve kalınlık
 * gruplarında toplu çizer; bir grupta önce dolgular, sonra çizgiler, en üstte yazılar çizilir. Bu sınıf nesneleri sıralı
 * katmanlara yerleştirir: katmanlar sırayla, her katman kendi içinde toplu çizilir. Ekran kaba bir ızgaraya bölünür;
 * sıra yalnızca örtüşen (aynı hücreye düşen) nesneler arasında korunur, örtüşmeyenler aynı katmanda birleşir.
 *
 * Korunan sıralar: dolgunun önceki ve sonraki her nesneyle (aynı renkteki dolgular aynı katmanda birleşebilir) ve
 * yazının kendisinden önceki çizgi ve yazılarla sırası. Çizgilerin birbirleriyle sırası korunmaz: kesişen iki ince
 * çizgide fark yalnızca kesişim pikselindedir, korunsaydı neredeyse her çizgi ayrı çizilirdi.
 */
export const ORDER_LINE = 0;
export const ORDER_AREA = 1;
export const ORDER_TEXT = 2;
export type OrderKind = typeof ORDER_LINE | typeof ORDER_AREA | typeof ORDER_TEXT;

/**
 * Hücre boyu (piksel) ve en çok hücre sayısı. Hücre küçüldükçe örtüşmeyen nesneler daha az ayrı katmana düşer (tümü
 * sığdırılmış 200 bin nesnelik planda 25 piksellik hücrede ~4300, 8 pikselde ~2500 toplu çizim); büyük ekranda hücre
 * büyür, ızgara sınırlı kalır.
 */
const CELL_PX = 8;
const MAX_CELLS = 65536;

export class DrawOrder {
  private readonly cols: number;
  private readonly rows: number;
  private readonly sx: number;
  private readonly sy: number;
  /** Hücredeki çizgi ve yazıların en üst katmanı (-1: yok). */
  private readonly thin: Int32Array;
  /** Hücredeki dolguların en üst katmanı (-1: yok) ve o katmandaki dolguların anahtarı (-1: birden çok anahtar). */
  private readonly area: Int32Array;
  private readonly areaKey: Int32Array;

  constructor(width: number, height: number) {
    width = Math.max(width, 1);
    height = Math.max(height, 1);
    const size = Math.max(CELL_PX, Math.sqrt((width * height) / MAX_CELLS));
    this.cols = Math.ceil(width / size);
    this.rows = Math.ceil(height / size);
    this.sx = 1 / size;
    this.sy = 1 / size;
    this.thin = new Int32Array(this.cols * this.rows);
    this.area = new Int32Array(this.cols * this.rows);
    this.areaKey = new Int32Array(this.cols * this.rows);
    this.reset();
  }

  /** Örtüden (WIPEOUT) sonra: önceki katmanlar çizilip örtüldü, yerleşim baştan başlar. */
  reset() {
    this.thin.fill(-1);
    this.area.fill(-1);
  }

  /**
   * Nesneyi ekrandaki kutusuyla (piksel; ekran dışı kenar hücrelerine düşer) yerleştirir, katmanını döndürür. Dolgunun
   * anahtarı (renk ve opaklık) aynı katmanda birleşebilecek dolguları belirler.
   */
  place(x0: number, y0: number, x1: number, y1: number, kind: OrderKind, key = 0): number {
    const { thin, area, areaKey, cols, rows } = this;
    const c0 = cell(x0 * this.sx, cols),
      c1 = cell(x1 * this.sx, cols);
    const r0 = cell(y0 * this.sy, rows),
      r1 = cell(y1 * this.sy, rows);
    let level = 0;
    for (let r = r0; r <= r1; r++)
      for (let c = r * cols + c0, end = r * cols + c1; c <= end; c++) {
        // Dolgu: önceki çizgi ve yazıların üstünde (sonraki katmanda), önceki dolguların üstünde; aynı anahtarlı dolgu
        // tek başına bulunduğu katmanda onlarla birleşir. Çizgi: önceki dolguların katmanında (dolgulardan sonra
        // çizilir). Yazı: önceki dolgu, çizgi ve yazıların katmanında ya da üstünde.
        const need =
          kind === ORDER_AREA
            ? Math.max(thin[c] + 1, area[c] + (area[c] >= 0 && areaKey[c] === key ? 0 : 1))
            : kind === ORDER_TEXT
              ? Math.max(thin[c], area[c])
              : area[c];
        if (need > level) level = need;
      }
    for (let r = r0; r <= r1; r++)
      for (let c = r * cols + c0, end = r * cols + c1; c <= end; c++) {
        if (kind !== ORDER_AREA) {
          if (thin[c] < level) thin[c] = level;
        } else if (area[c] < level) {
          area[c] = level;
          areaKey[c] = key;
        } else if (areaKey[c] !== key) areaKey[c] = -1;
      }
    return level;
  }
}

const cell = (v: number, count: number) => (v < 0 ? 0 : v >= count ? count - 1 : Math.floor(v));
