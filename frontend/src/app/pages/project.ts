import {
  Component,
  computed,
  DestroyRef,
  effect,
  inject,
  input,
  OnInit,
  signal,
  untracked,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Api, download } from '../core/api';
import { FileSizePipe, LocalDatePipe, sheetKey } from '../core/format';
import { errorMessage } from '../core/http';
import { defineTexts, lang, t } from '../core/i18n';
import { MessageService } from '../core/messages';
import { Discipline, Project, ProjectFile } from '../core/models';

const tp = defineTexts({
  backToProjects: { tr: 'Projelere dön', en: 'Back to projects' },
  summary: {
    tr: '{n} pafta · son değişiklik {date}',
    en: '{n} sheet · last change {date}|{n} sheets · last change {date}',
  },
  deleteProject: { tr: 'Projeyi sil', en: 'Delete project' },
  uploading: { tr: 'Yükleniyor: {file}', en: 'Uploading: {file}' },
  dropTitle: {
    tr: 'DXF ya da PDF paftalarını buraya sürükleyin veya seçin',
    en: 'Drag DXF or PDF sheets here, or click to choose',
  },
  dropHint: {
    tr: "Disiplin dosya adının önekinden belirlenir (MIM-, VAZ-, STA-, ELK-, MEK-, APL-). Aynı paftanın yeni sürümü için adın sonuna -R1, -R2 ya da -Revize ekleyin. PDF'e gömülü DXF varsa çizim ondan açılır.",
    en: 'The discipline comes from the file name prefix (MIM-, VAZ-, STA-, ELK-, MEK-, APL-). For a new version of a sheet, end the name with -R1, -R2 or -Revize. If a PDF has an embedded DXF, the drawing opens from it.',
  },
  sheets: { tr: 'Paftalar', en: 'Sheets' },
  showOld: { tr: 'Eski sürümleri göster ({n})', en: 'Show earlier versions ({n})' },
  colDiscipline: { tr: 'Disiplin', en: 'Discipline' },
  colFile: { tr: 'Dosya', en: 'File' },
  colVersion: { tr: 'Sürüm', en: 'Version' },
  colSize: { tr: 'Boyut', en: 'Size' },
  colUploaded: { tr: 'Yükleme', en: 'Uploaded' },
  embeddedHint: {
    tr: "PDF'ten çıkarılan gömülü DXF; görüntüleme ve karşılaştırma bu çizimden yapılır",
    en: 'The DXF embedded in the PDF; viewing and comparison use this drawing',
  },
  pdfOnly: { tr: 'Yalnızca PDF', en: 'PDF only' },
  oldVersion: { tr: 'Eski sürüm', en: 'Earlier version' },
  preparingHint: {
    tr: 'Büyük çizimler yüklendikten sonra arka planda ayrıştırılır; bitince görüntüleyici hemen açılır',
    en: 'Large drawings are parsed in the background after upload; once done, the viewer opens at once',
  },
  preparing: { tr: 'Görüntüleme hazırlanıyor…', en: 'Preparing for viewing…' },
  dxfError: { tr: 'DXF okunamadı', en: 'Could not read the DXF' },
  view: { tr: 'Görüntüle', en: 'View' },
  compareHint: {
    tr: 'Son iki sürümü nesne düzeyinde karşılaştır',
    en: 'Compare the last two versions object by object',
  },
  compare: { tr: 'Karşılaştır', en: 'Compare' },
  download: { tr: 'İndir', en: 'Download' },
  deleteVersion: { tr: 'Bu sürümü sil', en: 'Delete this version' },
  empty: {
    tr: 'Henüz dosya yok. Paftaları yukarıdaki alana sürükleyin.',
    en: 'No files yet. Drag sheets into the area above.',
  },
  confirmDeleteProject: {
    tr: '"{name}" projesi bütün dosyaları, sürümleri ve notlarıyla silinsin mi? Bu işlem geri alınamaz.',
    en: 'Delete the project "{name}" with all its files, versions and notes? This cannot be undone.',
  },
  deleted: { tr: '{name} silindi.', en: '{name} was deleted.' },
  uploaded: { tr: '{file} yüklendi.', en: '{file} uploaded.' },
  uploadedVersion: {
    tr: '{file} yüklendi (sürüm {version}).',
    en: '{file} uploaded (version {version}).',
  },
  confirmDeleteFile: {
    tr: '{file} (sürüm {version}) notlarıyla silinsin mi?',
    en: 'Delete {file} (version {version}) with its notes?',
  },
  confirmDeleteCurrent: {
    tr: '{file} (sürüm {version}) notlarıyla silinsin mi? Paftanın önceki sürümü güncel olur.',
    en: 'Delete {file} (version {version}) with its notes? The previous version of the sheet becomes current.',
  },
});

/** Yüklemede bir dosyanın sonucu: uyarı (PDF pafta olarak gösterilir) ya da hata (dosya alınmadı). */
interface UploadNote {
  fileName: string;
  text: string;
  error: boolean;
}

/** Projenin dosyaları: sürükle-bırak yükleme, sürümler, görüntüleme, karşılaştırma ve silme. */
@Component({
  selector: 'app-project',
  imports: [FormsModule, RouterLink, LocalDatePipe, FileSizePipe],
  styleUrl: './project.css',
  templateUrl: './project.html',
})
export class ProjectPage implements OnInit {
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  private readonly message = inject(MessageService);
  private readinessTimer?: ReturnType<typeof setTimeout>;
  private readonly cleanup = inject(DestroyRef).onDestroy(() => clearTimeout(this.readinessTimer));

  readonly id = input.required<string>();

  protected readonly t = t;
  protected readonly tp = tp;
  protected readonly project = signal<Project | null>(null);
  protected readonly files = signal<ProjectFile[]>([]);
  protected readonly disciplines = signal<Discipline[]>([]);
  protected readonly error = signal<string | null>(null);
  protected readonly showOldVersions = signal(false);
  protected readonly uploading = signal<string | null>(null);
  protected readonly dragging = signal(false);
  protected readonly notes = signal<UploadNote[]>([]);
  protected readonly renaming = signal(false);
  protected editName = '';

  protected readonly currentFiles = computed(() => this.files().filter((d) => d.isCurrent));
  /** Listelenen dosyalar, yeniden eskiye: son yüklenen en üstte. */
  protected readonly shownFiles = computed(() =>
    [...(this.showOldVersions() ? this.files() : this.currentFiles())].sort(
      (a, b) => Date.parse(b.uploadedAt) - Date.parse(a.uploadedAt) || b.id - a.id,
    ),
  );
  protected readonly oldCount = computed(() => this.files().length - this.currentFiles().length);
  /** Projedeki disiplinler ve güncel pafta sayıları (özet şeridi). */
  protected readonly summary = computed(() => {
    const counts = new Map<string, number>();
    for (const d of this.currentFiles())
      counts.set(d.discipline, (counts.get(d.discipline) ?? 0) + 1);
    return this.disciplines()
      .filter((t) => counts.has(t.code))
      .map((t) => ({ ...t, count: counts.get(t.code)! }));
  });

  constructor() {
    // Disiplin adları seçili dilde; dil değişince yeniden alınır.
    effect(() => {
      lang();
      untracked(() =>
        this.api
          .disciplines()
          .then((l) => this.disciplines.set(l))
          .catch(() => undefined),
      );
    });
  }

  async ngOnInit() {
    await this.load();
  }

  protected async load() {
    const id = Number(this.id());
    try {
      const [project, files] = await Promise.all([this.api.project(id), this.api.files(id)]);
      this.project.set(project);
      this.files.set(files);
      this.watchReadiness();
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  /** Arka planda hazırlanan DXF'ler bitene kadar dosya listesi birkaç saniyede bir yenilenir. */
  private watchReadiness() {
    clearTimeout(this.readinessTimer);
    if (
      !this.files().some((d) => d.viewerReadiness === 'Queued' || d.viewerReadiness === 'Preparing')
    )
      return;
    this.readinessTimer = setTimeout(async () => {
      try {
        this.files.set(await this.api.files(Number(this.id())));
      } catch {
        /* bir sonraki denemede yenilenir */
      }
      this.watchReadiness();
    }, 3000);
  }

  protected disciplineName(code: string) {
    return this.disciplines().find((t) => t.code === code)?.name ?? code;
  }

  /** Aynı paftanın DXF çizimli daha eski bir sürümü var mı (sürüm karşılaştırması yapılabilir). */
  protected hasEarlierDxf(d: ProjectFile) {
    const key = sheetKey(d.fileName);
    return (
      !!d.hasDxf &&
      this.files().some(
        (x) =>
          x.hasDxf &&
          x.version < d.version &&
          x.discipline === d.discipline &&
          sheetKey(x.fileName) === key,
      )
    );
  }

  // ---- Proje ----
  protected startRename() {
    this.editName = this.project()?.name ?? '';
    this.renaming.set(true);
  }

  protected async rename() {
    try {
      this.project.set(await this.api.renameProject(Number(this.id()), this.editName.trim()));
      this.renaming.set(false);
    } catch (e) {
      this.message.error(errorMessage(e));
    }
  }

  protected async removeProject() {
    const p = this.project();
    if (!p || !confirm(tp('confirmDeleteProject', { name: p.name }))) return;
    try {
      await this.api.deleteProject(p.id);
      this.message.success(tp('deleted', { name: p.name }));
      await this.router.navigateByUrl('/');
    } catch (e) {
      this.message.error(errorMessage(e));
    }
  }

  // ---- Dosyalar ----
  protected filesSelected(ev: Event) {
    const inputElement = ev.target as HTMLInputElement;
    const files = Array.from(inputElement.files ?? []);
    inputElement.value = '';
    return this.upload(files);
  }

  protected drop(ev: DragEvent) {
    ev.preventDefault();
    this.dragging.set(false);
    return this.upload(Array.from(ev.dataTransfer?.files ?? []));
  }

  protected dragOver(ev: DragEvent, status: boolean) {
    ev.preventDefault();
    this.dragging.set(status);
  }

  /** Dosyaları sırayla yükler; aynı pafta adıyla (-R1, -Revize…) yüklenen dosya yeni sürüm olur. */
  private async upload(files: File[]) {
    if (!files.length || this.uploading()) return;
    const notes: UploadNote[] = [];
    let success = 0;
    for (const [i, d] of files.entries()) {
      this.uploading.set(files.length > 1 ? `${d.name} (${i + 1}/${files.length})` : d.name);
      try {
        const r = await this.api.uploadFile(Number(this.id()), d);
        success++;
        if (r.warning) notes.push({ fileName: r.fileName, text: r.warning, error: false });
        else
          this.message.success(
            r.version > 1
              ? tp('uploadedVersion', { file: r.fileName, version: r.version })
              : tp('uploaded', { file: r.fileName }),
          );
      } catch (e) {
        notes.push({ fileName: d.name, text: errorMessage(e), error: true });
      }
    }
    this.uploading.set(null);
    this.notes.set(notes);
    if (success) await this.load();
  }

  protected async downloadFile(d: ProjectFile) {
    try {
      download(await this.api.fileContent(d.id), d.fileName);
    } catch (e) {
      this.message.error(errorMessage(e));
    }
  }

  protected async removeFile(d: ProjectFile) {
    const key = d.isCurrent && d.version > 1 ? 'confirmDeleteCurrent' : 'confirmDeleteFile';
    if (!confirm(tp(key, { file: d.fileName, version: d.version }))) return;
    try {
      await this.api.deleteFile(d.id);
      await this.load();
    } catch (e) {
      this.message.error(errorMessage(e));
    }
  }
}
