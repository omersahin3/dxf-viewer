import { ProjectFile, Markup } from '../../core/models';
import { HttpErrorResponse } from '@angular/common/http';
import { errorMessage } from '../../core/http';

/** Notun bırakıldığı önceki sürümün numarası; açık dosyanın notuysa ya da başka bir dosyanınsa boş. */
export function noteVersion(
  i: Markup,
  fileId: number | undefined,
  versions: ProjectFile[],
): number | null {
  if (i.fileId === fileId) return null;
  return versions.find((x) => x.id === i.fileId)?.version ?? null;
}

/** Not numarasının rengi: kapatılan gri, önceki sürümünki mavi, ötekiler kendi rengi. */
export function noteColor(i: Markup, version: number | null) {
  if (i.isResolved) return '#64748b';
  if (version !== null) return '#2563eb';
  return i.color ?? '#ea580c';
}

/** Kaydetme hatasının iletisi: bağlantı ya da sunucu hatasında yeniden denenmesi istenir. */
export function saveErrorText(e: unknown) {
  return e instanceof HttpErrorResponse && (e.status === 0 || e.status >= 500)
    ? 'İşaretleme kaydedilemedi, lütfen tekrar deneyiniz.'
    : errorMessage(e);
}
