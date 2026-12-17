/** Proje: dosyaları (paftalar ve sürümleri) ve notlarıyla. */
export interface Project {
  id: number;
  name: string;
  createdAt: string;
  updatedAt: string;
  /** Güncel sürümdeki dosya sayısı. */
  fileCount: number;
}

/** Disiplin (dosya adının önekinden: MIM-01.pdf → MIM). */
export interface Discipline {
  code: string;
  name: string;
}

export interface ProjectFile {
  id: number;
  discipline: string;
  fileName: string;
  version: number;
  isCurrent: boolean;
  size: number;
  sha256: string;
  uploadedBy: string;
  uploadedAt: string;
  /** DXF çizimi olan dosya: görüntüleme için arka planda hazırlık durumu. */
  viewerReadiness?: 'None' | 'Queued' | 'Preparing' | 'Ready' | 'Error' | null;
  viewerError?: string | null;
  /** Dosya DXF'tir ya da PDF'ten gömülü DXF çıkarılmıştır: görüntüleyici DXF görünümünde açar. */
  hasDxf?: boolean;
  /** PDF'ten çıkarılan gömülü DXF dosyasının adı ve boyutu. */
  embeddedDxfName?: string | null;
  embeddedDxfSize?: number | null;
}

export interface UploadResult {
  id: number;
  fileName: string;
  version: number;
  discipline: string;
  /** PDF'te kullanılabilir gömülü DXF yoksa nedeni: dosya PDF olarak gösterilir. */
  warning?: string | null;
}

export interface Markup {
  id: number;
  fileId: number;
  projectId: number;
  author: string;
  x: number;
  y: number;
  page: number;
  /** "dxf" (çizim koordinatı) ya da "pdf" (sayfa); boşsa eski kayıt, dosyanın türünden çıkarılır. */
  space?: 'dxf' | 'pdf' | null;
  text: string;
  /** İşaretleme aracı; boşsa not iğnesi. */
  kind?: MarkupKind | null;
  /** Şeklin geometrisi (JSON): {"points": [[x, y], …], "height"?, "entity"?}. */
  shape?: string | null;
  color?: string | null;
  isResolved: boolean;
  date: string;
  /** Nota yazılan açıklama. */
  response?: string | null;
  responseBy?: string | null;
  responseAt?: string | null;
  resolvedBy?: string | null;
  resolvedAt?: string | null;
}

/** İşaretleme araçları. */
export type MarkupKind =
  | 'pin'
  | 'line'
  | 'polyline'
  | 'rect'
  | 'circle'
  | 'cloud'
  | 'arrow'
  | 'freehand'
  | 'text'
  | 'dimension'
  | 'highlight';

/** DXF yanıtlarında boş alanlar gönderilmez. */
/** Tıklanan nesne (REQ-M05-23): tam geometrisiyle varlık, kaynağı ve ölçüleri (çizim biriminde). */
export interface DxfPick {
  index: number;
  entity: DxfEntity;
  /** Varlığı üreten model alanı nesnesi: DXF türü (INSERT, DIMENSION…), AutoCAD tanıtıcısı, blok referansıysa blok adı. */
  source: { type: string; handle: string | null; blockName: string | null } | null;
  /** Uzunluk ya da kapalı şeklin çevresi. */
  length: number | null;
  area: number | null;
  /**
   * "paper": düzende kağıttaki nesne (geometri ve ölçüler kağıt biriminde); "model": model nesnesi (düzende seçildiyse
   * viewport sıradaki görünüm penceresinden; geometri ve ölçüler model biriminde).
   */
  space?: 'paper' | 'model' | null;
  viewport?: number | null;
}

/** Kağıt alanı düzeni (sekmesi): adı, kağıttaki varlık ve görünüm penceresi sayısı. */
export interface DxfLayoutSummary {
  index: number;
  name: string;
  entityCount: number;
  viewportCount: number;
}

/**
 * Görünüm penceresi: kağıtta center merkezli width × height dikdörtgen (clip varsa o çokgen); içinde modelin viewCenter
 * çevresi scale ölçeğinde (kağıt birimi / model birimi) ve twist açısıyla (derece) döndürülmüş görünür. frozenLayers
 * yalnızca bu pencerede gizlenen katmanlar; içerik kağıttaki varlıklardan order sıradakinden önce çizilir.
 */
export interface DxfViewport {
  center: [number, number];
  width: number;
  height: number;
  viewCenter: [number, number];
  scale: number;
  twist?: number | null;
  frozenLayers?: string[] | null;
  clip?: [number, number][] | null;
  order: number;
}

/** Düzenin içeriği: kağıttaki varlıklar (kağıt koordinatında), kâğıt ve görünüm pencereleri. */
export interface DxfLayoutData {
  index: number;
  name: string;
  /** Kağıt birimi inç mi; değilse mm. */
  inches?: boolean | null;
  /** Pencerelerdeki kesikli çizgilerin desen boyu kağıt biriminde mi ($PSLTSCALE); değilse model biriminde. */
  paperLinetypes?: boolean | null;
  paper?: DxfBox | null;
  bounds?: DxfBox | null;
  unsupportedEntityCount: number;
  viewports: DxfViewport[];
  entities: DxfEntity[];
}

export interface DxfEntity {
  type: string;
  layer: string;
  /** ACI dizini (1–255) ya da gerçek renk (16777216 + 0xRRGGBB); yoksa katmanın rengi. */
  color?: number | null;
  points: [number, number][];
  isClosed?: boolean;
  radius?: number | null;
  startAngle?: number | null;
  endAngle?: number | null;
  text?: string | null;
  height?: number | null;
  /** Yazı açısı (derece, saat yönünün tersine). */
  angle?: number | null;
  /** HATCH: her sınır halkasının noktalar içindeki başlangıç sırası. */
  rings?: number[] | null;
  /** HATCH/SOLID dolgu deseni; "SOLID" tam dolgudur. */
  pattern?: string | null;
  /** MTEXT bağlantı noktası: 1–3 üst, 4–6 orta, 7–9 alt (sol, orta, sağ); yoksa konum taban çizgisinin soludur. */
  attachment?: number | null;
  /** MTEXT satır kaydırma genişliği; daha uzun satırlar sözcük sınırından alta iner. */
  width?: number | null;
  /** Yazının genişlik çarpanı: harfler yazı yönünde bu oranda daralır (0,8 → %80); yoksa 1. */
  widthFactor?: number | null;
  /** Yazı tipi ailesi (ör. "Arial"); yoksa görüntüleyicinin varsayılanı (SHX yazı tipleri). */
  font?: string | null;
  bold?: boolean | null;
  italic?: boolean | null;
  /** Ters yazı: harfler yazının kendi X ekseninde aynalanır ve yazı konumun öbür yanına uzanır. */
  backward?: boolean | null;
  /**
   * MTEXT paragraf hizaları, paragraf başına bir harf: 'l' sola, 'c' ortaya, 'r' sağa; satırlar yazı bloğunun
   * sütununda (tanımlı genişlik varsa o, yoksa en geniş satır) hizalanır. Yoksa bağlantı noktasının sütunu.
   */
  alignment?: string | null;
  /** MTEXT paragraf girintileri ve sekme durakları, paragraf başına; yoksa girinti ve sekme yoktur. */
  paragraphs?: DxfParagraph[] | null;
  /**
   * Yazının bölüm biçimleri, metindeki sırayla (yazının ortasındaki biçim kodlarından); yoksa yazının tamamı varlığın
   * kendi biçimindedir.
   */
  spans?: DxfTextSpan[] | null;
  /** Çizgi tipi adı; yoksa katmanınki. Deseni olmayan adlar (Continuous) düz çizilir. */
  linetype?: string | null;
  /** Çizgi tipi ölçeği (nesnenin kendi ölçeği × blok ölçeği); yoksa 1. Çizimin genel ölçeği ayrıca uygulanır. */
  linetypeScale?: number | null;
  /**
   * Çizgi kalınlığı, mm'nin yüzde biri: yoksa katmanınki; eksi değerler (-3 varsayılan, model alanında kalan -2 bloğa
   * göre) çizimin varsayılan kalınlığıdır.
   */
  lineweight?: number | null;
  /** Opaklık, 0 (tam saydam) – 255 (opak): yoksa katmanınki; eksi değer (model alanında kalan "bloğa göre") opaktır. */
  alpha?: number | null;
  /**
   * Çoklu çizgi genişliği, çizim birimi: tek değer sabit genişlik; değilse noktalar arasındaki her kenarın başlangıç ve
   * bitiş genişliği (kapalı çizgide son noktadan ilkine giden kenar dahil).
   */
  widths?: number[] | null;
  /** Tarama desen çizgileri (desenli taramalarda); yoksa alan yarı saydam doldurulur. */
  patternLines?: DxfHatchLine[] | null;
  /** Degrade dolgu (HATCH); yoksa dolgu tek renklidir. */
  gradient?: DxfGradient | null;
}

/**
 * Degrade dolgu: name AutoCAD'in dokuz degradesinden biri (LINEAR, CYLINDER, INVCYLINDER, SPHERICAL, INVSPHERICAL,
 * HEMISPHERICAL, INVHEMISPHERICAL, CURVED, INVCURVED); renkler ACI ya da gerçek renk. color2 yoksa (tek renkli degrade)
 * ilk renkten tint açıklığıyla (0 koyu – 1 açık) üretilir. angle yön (derece), shift ortalanmamışlık (0–1); mirrored
 * aynalı blokta "yukarı" yönün de aynalandığını söyler.
 */
export interface DxfGradient {
  name: string;
  color1: number;
  color2?: number | null;
  angle?: number | null;
  shift?: number | null;
  tint?: number | null;
  mirrored?: boolean | null;
}

/**
 * SHX yazı tipinin çizimde yazılan harfleri: karakter → [ilerleme, çizgiler (x, y, x, y…)], yazı tipi biriminde ve y
 * yukarı; above büyük harf yüksekliği. file: sunucuda istenen yazı tipi yoksa yerine gelen (yedek).
 */
export interface DxfShxFont {
  file?: string | null;
  above: number;
  below: number;
  glyphs: Record<string, [number, number[][]]>;
}

/**
 * Karmaşık çizgi tipindeki şekil ya da yazı: desenin element sıradaki öğesinin bittiği noktadan x kadar ileride, y
 * kadar solda (desen birimi; çizgi tipi ölçekleriyle büyür). rotation derece: çizginin yönüne göre, absolute ise X
 * eksenine göre. Şeklin çizgileri (x, y, x, y…) ölçeği uygulanmış, döndürülmemiş; yazının sol alt köşesi yerleşim
 * noktasındadır. extent: yerleşim noktasından en uzak noktası (ekran dışını atlamak için).
 */
export interface DxfLinetypeShape {
  element: number;
  x?: number | null;
  y?: number | null;
  rotation?: number | null;
  absolute?: boolean | null;
  strokes?: number[][] | null;
  extent: number;
  text?: string | null;
  height?: number | null;
  widthFactor?: number | null;
  font?: string | null;
}

/** Çizimin SHX yazı tipleri (adı küçük harfli dosya adı: "romans.shx"); sunucuda bulunamayanlar listede yoktur. */
export interface DxfFonts {
  fonts: Record<string, DxfShxFont>;
}

/**
 * Tarama deseninin bir çizgi ailesi, çizim biriminde (desen ölçeği ve açısı uygulanmış): başlangıç noktasından açı
 * yönünde giden çizgi, kaydırma vektörü adımlarıyla tekrarlanır. Kesikler: artı çizgi, eksi boşluk, 0 nokta; boşsa
 * çizgiler kesintisizdir.
 */
export interface DxfHatchLine {
  angle: number;
  base: [number, number];
  offset: [number, number];
  dashes: number[];
}

/**
 * Yazının bir bölümünün biçimi: start konumundaki karakterden sonraki bölümün başına (sonuncusunda yazının sonuna)
 * kadar. Değerler mutlaktır; yükseklik çizim birimidir.
 */
export interface DxfTextSpan {
  start: number;
  height: number;
  /** Yoksa 1. */
  widthFactor?: number | null;
  font?: string | null;
  bold?: boolean | null;
  italic?: boolean | null;
  /** ACI rengi (1–255), 256 (katmanın rengi) ya da gerçek renk (16777216 + 0xRRGGBB); yoksa yazının kendi rengi. */
  color?: number | null;
  underline?: boolean | null;
  overline?: boolean | null;
  strike?: boolean | null;
  /** Eğiklik açısı (derece; artıysa harfler sağa yatar). */
  oblique?: number | null;
  /** Harf aralığı çarpanı; yoksa 1. */
  tracking?: number | null;
  /** Satırdaki dikey hiza: 0 (yoksa) taban çizgisi, 1 orta, 2 üst. */
  verticalAlign?: number | null;
  /**
   * Yığılmış yazı: '/' yatay çizgili kesir, '#' eğik çizgili kesir, '^' çizgisiz (tolerans, üst ya da alt simge).
   * Bölüm yalnızca yığını kapsar: üst kısım (split karakter), iki kısım da doluysa bir ayraç ve alt kısım.
   */
  stack?: string | null;
  split?: number | null;
}

/**
 * MTEXT paragraf biçimi; uzunluklar çizim birimidir, yazı ekseninde sütunun sol kenarından. indent ilk satırın sol
 * girintiye göre kayması (eksiyse asılı girinti), left/right sol ve sağ girinti, tabs sekme durakları (artan),
 * tabSize durakların ardından varsayılan sekme aralığı.
 */
export interface DxfParagraph {
  indent: number;
  left: number;
  right: number;
  tabs: number[];
  tabSize: number;
}

export interface DxfBox {
  minX: number;
  minY: number;
  maxX: number;
  maxY: number;
}

/** PAFTA katmanındaki çerçeveden bulunan pafta (ör. kat planı). */
export interface DxfRegion extends DxfBox {
  name: string;
}

export interface DxfData {
  fileId: number;
  fileName: string;
  version: number;
  dxfVersion?: string | null;
  unit?: number | null;
  unsupportedEntityCount: number;
  /** Açılan blok referansı (INSERT, DIMENSION) sayısı. */
  blockReferenceCount: number;
  bounds?: DxfBox | null;
  /** Katmanlar; renk ACI dizini ya da gerçek renk (16777216 + 0xRRGGBB), çizgi kalınlığı mm'nin yüzde biri (yoksa varsayılan). */
  layers: {
    name: string;
    color: number;
    linetype?: string | null;
    lineweight?: number | null;
    alpha?: number | null;
    entityCount: number;
  }[];
  /** Kesikli çizgi tiplerinin desenleri, çizim birimi: artı çizgi, eksi boşluk, 0 nokta. */
  linetypes?: Record<string, number[]> | null;
  /** Karmaşık çizgi tiplerinin şekil ve yazıları (çizgi tipinin adına göre). */
  linetypeShapes?: Record<string, DxfLinetypeShape[]> | null;
  /** Çizimin genel çizgi tipi ölçeği ($LTSCALE). */
  linetypeScale?: number | null;
  /** Varsayılan çizgi kalınlığı ($LWDEFAULT, mm'nin yüzde biri). */
  lineweightDefault?: number | null;
  /** Çizgi kalınlıkları gösterilsin mi ($LWDISPLAY): görüntüleyici kalınlıkları bu ayarla açar. */
  lineweightDisplay?: boolean | null;
  regions: DxfRegion[];
  /** İçeriği olan kağıt alanı düzenleri, sekme sırasıyla. */
  layouts?: DxfLayoutSummary[] | null;
  totalEntities: number;
  /** Büyük çizim: varlıklar görünür alana göre ayrıca istenir. */
  chunked: boolean;
  entities: DxfEntity[];
}

/** Birbirine yakın değişikliklerin toplandığı alan; bir pafta çerçevesinin içindeyse onun adı. */
export interface DxfChangeArea extends DxfBox {
  added: number;
  deleted: number;
  changed: number;
  region?: string | null;
}

/** İki DXF sürümünün nesne düzeyinde karşılaştırması; varlık listelerinde yalnızca farklar vardır. */
export interface DxfComparison {
  before: { fileId: number; version: number; fileName: string };
  after: { fileId: number; version: number; fileName: string };
  /** İki dosya aynı paftanın sürümleri mi; değilse projedeki iki ayrı DXF karşılaştırılmıştır. */
  sameSheet?: boolean;
  summary: {
    added: number;
    deleted: number;
    changed: number;
    unchanged: number;
    withoutGeometry: number;
  };
  /** Görüntülenemeyen türlerdeki (ör. MULTILEADER) değişiklikler. */
  withoutGeometryTypes: { type: string; count: number }[];
  warnings: string[];
  areas: DxfChangeArea[];
  added: DxfEntity[];
  deleted: DxfEntity[];
  /** Değişen nesnelerin yeni hâli; eski hâli changedBefore'dadır. */
  changed: DxfEntity[];
  changedBefore: DxfEntity[];
  /** Fark çok büyük: varlıkların bir kısmı gönderilmedi. */
  truncated: boolean;
}

export interface DxfViewResponse {
  entities: DxfEntity[];
  total: number;
  simplified: boolean;
}
