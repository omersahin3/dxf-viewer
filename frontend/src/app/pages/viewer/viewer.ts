import {
  DxfComparison,
  DxfData,
  ProjectFile,
  DxfPick,
  DxfBox,
  DxfEntity,
  DxfViewport,
  Markup,
  MarkupKind,
  DxfRegion,
  DxfLayoutData,
  DxfViewResponse,
} from '../../core/models';
import { errorMessage } from '../../core/http';
import { ComparePanel } from './panels/compare-panel';
import { DisciplinesPanel } from './panels/disciplines-panel';
import { InfoPanel } from './panels/info-panel';
import { LayersPanel } from './panels/layers-panel';
import { NotesPanel } from './panels/notes-panel';
import { RegionsPanel } from './panels/regions-panel';
import { ViewerToolbar } from './viewer-toolbar';
import {
  Component,
  computed,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  input,
  OnInit,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { Router, RouterLink } from '@angular/router';
import { Api, download } from '../../core/api';
import { LocalNumberPipe, LocalDatePipe, sheetKey } from '../../core/format';
import { lang, t } from '../../core/i18n';
import { MessageService } from '../../core/messages';
import { TRUE_COLOR, prefersDark, screenColor } from './colors';
import { changeSwatch, comparisonTitle, diffColors } from './diff';
import {
  DISCIPLINE_COLORS,
  EXTRA_DISCIPLINE_COLORS,
  Overlay,
  disciplineLabel,
} from './disciplines';
import { InfoRow, entityInfoRows } from './entity-info';
import {
  boxes,
  contains,
  insideViewport,
  modelToPaper,
  paperToModel,
  viewportOutline,
} from './geometry';
import { Linetypes, lineweightPixels } from './linetypes';
import {
  MARKUP_COLORS,
  MARKUP_ICONS,
  MARKUP_TOOLS,
  TWO_POINT_KINDS,
  drawMarkupShape,
  geometryBounds,
  markupGeometry,
  markupLabel,
} from './markup-shapes';
import { noteColor, noteVersion, saveErrorText } from './notes';
import { BatchOptions, RenderView, drawBatched } from './renderer';
import { SNAP_KINDS, SnapKind, SnapPoint, SnapSource, findSnap, snapLabel } from './snap';
import { addShxFonts } from './text';
import { tv } from './texts';
import { ChangeKind, Point, Tool, View } from './types';
import {
  areaInUnit,
  areaOnPaper,
  formatNumber,
  lengthInUnit,
  lengthOnPaper,
  unitLabel,
} from './units';

/** Bilgi aracında tıklama toleransı (ekran pikseli). */
const PICK_TOLERANCE_PX = 6;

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

@Component({
  selector: 'app-viewer',
  host: {
    '(document:keydown)': 'onKey($event)',
    '(document:fullscreenchange)': 'onFullscreenChange()',
  },
  imports: [
    FormsModule,
    RouterLink,
    LocalDatePipe,
    LocalNumberPipe,
    InfoPanel,
    DisciplinesPanel,
    ComparePanel,
    RegionsPanel,
    LayersPanel,
    NotesPanel,
    ViewerToolbar,
  ],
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
  protected readonly typeNames = signal(new Map<string, string>());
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
  protected readonly t = tv;
  protected readonly tc = t;
  /** Düzen sekmesinin adı: adsız kağıt alanına çözümleyicinin verdiği ad seçili dilde gösterilir. */
  protected layoutName(name: string) {
    return name === 'Kağıt alanı' ? tv('paperSpace') : name;
  }
  protected readonly noteDraft = signal<{ world: Point; screen: Point } | null>(null);
  protected noteText = '';

  // ---- İşaretleme (REQ-M05-28…31): not eklenir, açıklama yazılır, not kapatılır ya da yeniden açılır.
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
  protected readonly markupHint = computed(
    () => MARKUP_TOOLS.find((t) => t.kind === this.markupKind())?.hint ?? '',
  );
  protected pdfPage = 1;
  protected readonly showResolved = signal(false);
  protected readonly selectedRegion = signal<DxfRegion | null>(null);
  protected readonly regionFilter = signal('');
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
  protected readonly paperUnit = computed(() => (this.layout()?.inches ? tv('inch') : 'mm'));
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

  /** Karşılaştırmanın başlığı (bkz. comparisonTitle). */
  protected readonly diffTitle = comparisonTitle;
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
  /** Bilgi aracıyla tıklanan nesnenin özellikleri (bkz. entityInfoRows). */
  protected readonly pickRows = computed<InfoRow[]>(() => {
    const p = this.picked();
    const d = this.dxf();
    if (!p || p === 'none' || !d) return [];
    return entityInfoRows(p, d, {
      inLayout: this.inLayout(),
      paperUnit: this.paperUnit(),
      dark: this.dark,
    });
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
  protected readonly unitName = computed(() => unitLabel(this.dxf()?.unit));

  // Görünüm: dünya koordinatındaki merkez ve ölçek (piksel / birim).
  private center: Point = { x: 0, y: 0 };
  private scale = 1;
  private width = 0;
  private height = 0;
  private drag: { x: number; y: number; onPointerMove: boolean } | null = null;
  private drawRequest = 0;
  private pdfObjectUrl: string | null = null;
  private readonly dark = prefersDark();
  /** Tuvalin arka planı (düzende kâğıdın rengi); örtüler (WIPEOUT) bu renkle doldurulur. */
  private readonly background = this.dark ? '#0b1220' : '#fbfbf8';
  /** Düzende kâğıdın dışında kalan zemin. */
  private readonly desk = this.dark ? '#1b2436' : '#d5d9e0';
  /** Bilgi aracıyla seçilen nesnenin vurgu rengi. */
  private readonly pickColor = this.dark ? '#22d3ee' : '#0891b2';
  /** Karşılaştırma renkleri (bkz. diffColors). */
  protected readonly diffColor = diffColors(this.dark);

  /** Gösterge rengi; silinenler çizimdeki gibi kesik görünür. */
  protected diffSwatch(kind: ChangeKind): string {
    return changeSwatch(kind, this.diffColor);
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
    // Dil değişince disiplin adları yeniden alınır, çizimdeki ölçü ve not etiketleri yeniden çizilir.
    let firstRun = true;
    effect(() => {
      lang();
      if (firstRun) {
        firstRun = false;
        return;
      }
      untracked(() => {
        this.api
          .disciplines()
          .then((l) => this.typeNames.set(new Map(l.map((d) => [d.code, d.name]))))
          .catch(() => undefined);
        this.draw();
      });
    });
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
      this.typeNames.set(new Map(disciplines.map((d) => [d.code, d.name])));
      const d = files.find((x) => x.id === fileId);
      if (!d) throw new Error(tv('fileNotFound'));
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
      : `${this.lengthText(n / vp.scale)} (${tv('onPaper', { value: this.paperLengthText(n) })})`;
  }

  /** Alan ölçümünün alanı: düzende kağıtta, köşeler aynı penceredeyse modeldeki karşılığıyla. */
  protected measuredArea(m: { area: number; scale: number | null }, short = false) {
    if (!this.inLayout()) return this.areaText(m.area, short);
    if (!m.scale) return this.paperAreaText(m.area);
    const model = this.areaText(m.area / m.scale ** 2, short);
    return short ? model : `${model} (${tv('onPaper', { value: this.paperAreaText(m.area) })})`;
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

  protected readonly formatNumber = formatNumber;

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
      drawBatched(
        this.renderView(),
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
      drawBatched(
        this.renderView(),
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
      drawBatched(
        this.renderView(),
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
      drawBatched(
        this.renderView(),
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
    const label = snapLabel(s.kind);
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
    drawBatched(
      this.renderView(),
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

  protected badgeColor(i: Markup) {
    return noteColor(i, this.markupVersion(i));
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
      drawBatched(
        this.renderView(),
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

  /** Çizim fonksiyonlarına verilen görünüm: o anki merkez, ölçek, tuval boyutu ve çizgi tipleri. */
  private renderView(): RenderView {
    return {
      center: this.center,
      scale: this.scale,
      width: this.width,
      height: this.height,
      linetypes: this.linetypes(),
      linetypeFactor: this.linetypeFactor,
      boxCache: this.boxCache,
    };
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
    return disciplineLabel(f, this.typeNames());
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
  private alignmentWarning(other: DxfData): (() => string) | undefined {
    const main = this.dxf();
    const a = main?.bounds,
      b = other.bounds;
    const unit = (u: number) =>
      u === 1 ? tv('inch') : ({ 4: 'mm', 5: 'cm', 6: 'm' }[u] ?? String(u));
    if (main?.unit != null && other.unit != null && main.unit !== other.unit) {
      const params = { unit: unit(other.unit), main: unit(main.unit) };
      return () => tv('unitMismatch', params);
    }
    if (a && b && (b.minX > a.maxX || b.maxX < a.minX || b.minY > a.maxY || b.maxY < a.minY))
      return () => tv('positionMismatch');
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
        this.message.error(tv('nothingToHighlight'));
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
      this.message.error(tv('fullscreenDenied'));
    }
  }

  protected onFullscreenChange() {
    this.fullscreen.set(
      !!document.fullscreenElement &&
        document.fullscreenElement === this.layoutRef()?.nativeElement,
    );
  }

  /** Uzunluk, çizim biriminde. */
  protected lengthText(n: number) {
    return lengthInUnit(n, this.dxf()?.unit);
  }

  /** Alan, çizim biriminde (bkz. areaInUnit). */
  protected areaText(a: number, short = false) {
    return areaInUnit(a, this.dxf()?.unit, short);
  }

  /** Uzunluk, düzenin kağıt biriminde (mm ya da inç). */
  protected paperLengthText(n: number) {
    return lengthOnPaper(n, this.paperUnit());
  }

  /** Alan, düzenin kağıt biriminin karesinde. */
  protected paperAreaText(a: number) {
    return areaOnPaper(a, this.paperUnit());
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
    if (kind === 'pin') return tv('notePlaceholder');
    if (kind === 'text') return tv('textPlaceholder');
    return tv('optionalNotePlaceholder', { label: markupLabel(kind) });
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
      this.message.success(tv('markupAdded', { label: markupLabel(kind) }));
      this.draw();
    } catch (e) {
      this.message.error(saveErrorText(e));
    } finally {
      this.saving.set(false);
    }
  }

  protected replaceMarkup(g: Markup) {
    this.allMarkups.update((l) => l.map((x) => (x.id === g.id ? g : x)));
    this.draw();
  }

  /** Silinen işaretleme listeden çıkarılır. */
  protected removeMarkup(id: number) {
    this.allMarkups.update((l) => l.filter((x) => x.id !== id));
    this.draw();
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

  /** Not önceki bir sürüme bırakılmışsa o sürümün numarası; bu sürümün notuysa null. */
  protected markupVersion(i: Markup): number | null {
    return noteVersion(i, this.file()?.id, this.versions());
  }
}
