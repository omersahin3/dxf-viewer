import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import {
  Discipline,
  DxfBox,
  DxfComparison,
  DxfData,
  DxfFonts,
  DxfLayoutData,
  DxfPick,
  DxfViewResponse,
  Markup,
  MarkupKind,
  Project,
  ProjectFile,
  UploadResult,
} from './models';
import { Lang, lang } from './i18n';

/** DXF Görüntüleyici REST API istemcisi. Tüm çağrılar Promise döner; bileşenler sonucu signal'lara yazar. */
@Injectable({ providedIn: 'root' })
export class Api {
  private readonly http = inject(HttpClient);
  /** Disiplin adları dile göre değişir; her dil için bir kez alınır. */
  private readonly disciplineCache = new Map<Lang, Promise<Discipline[]>>();

  private get<T>(
    url: string,
    params?: Record<string, string | number | boolean | undefined | null>,
  ) {
    let p = new HttpParams();
    for (const [k, v] of Object.entries(params ?? {}))
      if (v !== undefined && v !== null && v !== '') p = p.set(k, String(v));
    return firstValueFrom(this.http.get<T>(url, { params: p }));
  }
  private post<T>(url: string, body: unknown = {}) {
    return firstValueFrom(this.http.post<T>(url, body));
  }
  private put<T>(url: string, body: unknown) {
    return firstValueFrom(this.http.put<T>(url, body));
  }
  private delete(url: string) {
    return firstValueFrom(this.http.delete<void>(url));
  }

  /** Disiplinler (dosya adı önekleri ve adları); bir kez alınır. */
  disciplines(): Promise<Discipline[]> {
    const l = lang();
    let cached = this.disciplineCache.get(l);
    if (!cached) {
      cached = this.get<Discipline[]>('/api/disciplines').catch((e) => {
        this.disciplineCache.delete(l);
        throw e;
      });
      this.disciplineCache.set(l, cached);
    }
    return cached;
  }

  // Projeler
  projects = () => this.get<Project[]>('/api/projects');
  project = (id: number) => this.get<Project>(`/api/projects/${id}`);
  createProject = (name: string) =>
    this.post<{ id: number; name: string }>('/api/projects', { name });
  renameProject = (id: number, name: string) => this.put<Project>(`/api/projects/${id}`, { name });
  deleteProject = (id: number) => this.delete(`/api/projects/${id}`);

  // Dosyalar
  files = (projectId: number) => this.get<ProjectFile[]>(`/api/projects/${projectId}/files`);
  uploadFile(projectId: number, file: File) {
    const f = new FormData();
    f.append('file', file, file.name);
    return this.post<UploadResult>(`/api/projects/${projectId}/files`, f);
  }
  deleteFile = (fileId: number) => this.delete(`/api/files/${fileId}`);
  fileContent = (fileId: number) =>
    firstValueFrom(this.http.get(`/api/files/${fileId}/content`, { responseType: 'blob' }));
  /** PDF'ten çıkarılan gömülü DXF. */
  embeddedDxf = (fileId: number) =>
    firstValueFrom(this.http.get(`/api/files/${fileId}/embedded-dxf`, { responseType: 'blob' }));
  dxf = (fileId: number) => this.get<DxfData>(`/api/files/${fileId}/dxf`);
  /** Büyük çizimlerde görünür alandaki varlıklar; piksel = bir ekran pikselinin çizim birimindeki karşılığı. */
  dxfEntities = (fileId: number, k: DxfBox & { pixel: number }) =>
    this.get<DxfViewResponse>(`/api/files/${fileId}/dxf/entities`, { ...k });
  /** Kağıt alanı düzeninin içeriği (sekme açılınca). */
  dxfLayout = (fileId: number, index: number) =>
    this.get<DxfLayoutData>(`/api/files/${fileId}/dxf/layouts/${index}`);
  /** Çizimdeki SHX yazı tiplerinin kullanılan harfleri. */
  dxfFonts = (fileId: number) => this.get<DxfFonts>(`/api/files/${fileId}/dxf/fonts`);
  /** Tıklanan nesne; tolerans ve konum çizim biriminde (düzen verilmişse kağıt biriminde). Nesne yoksa null. */
  pickEntity = (
    fileId: number,
    k: { x: number; y: number; tolerance: number; hiddenLayers: string[]; layout?: number },
  ) => this.post<DxfPick | null>(`/api/files/${fileId}/dxf/pick`, k);
  /** İki sürümün farkı; sıra önemsiz, eski sürüm "önce" sayılır. */
  compare = (fileId: number, otherId: number) =>
    this.get<DxfComparison>(`/api/files/${fileId}/compare/${otherId}`);

  // İşaretlemeler ve notlar
  markups = (projectId: number, fileId?: number) =>
    this.get<Markup[]>(`/api/projects/${projectId}/markups`, { fileId });
  addMarkup = (
    fileId: number,
    g: {
      x: number;
      y: number;
      page: number;
      space: 'dxf' | 'pdf';
      text: string;
      kind?: MarkupKind;
      shape?: string;
      color?: string;
    },
  ) => this.post<Markup>(`/api/files/${fileId}/markups`, g);
  resolveMarkup = (id: number, isResolved: boolean) =>
    firstValueFrom(this.http.patch<Markup>(`/api/markups/${id}`, { isResolved }));
  /** Nota açıklama; boş metin açıklamayı siler. */
  respondMarkup = (id: number, text: string) =>
    this.put<Markup>(`/api/markups/${id}/response`, { text });
  deleteMarkup = (id: number) => this.delete(`/api/markups/${id}`);
}

/** Blob içeriğini tarayıcıda indirme olarak başlatır. */
export function download(blob: Blob, name: string): void {
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = name;
  a.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
