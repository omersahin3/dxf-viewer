import { Component, inject, input, model, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api } from '../../../core/api';
import { LocalDatePipe } from '../../../core/format';
import { errorMessage } from '../../../core/http';
import { t } from '../../../core/i18n';
import { MessageService } from '../../../core/messages';
import { Markup, ProjectFile } from '../../../core/models';
import { Overlay } from '../disciplines';
import { MARKUP_ICONS, markupLabel } from '../markup-shapes';
import { noteColor, noteVersion, saveErrorText } from '../notes';
import { tv } from '../texts';
import { View } from '../types';

/**
 * İşaretlemeler (REQ-M05-28…31): açık görünümün notları; tıklanan nota gidilir, açıklama yazılır, not kapatılır ya da
 * yeniden açılır, silinir. PDF görünümünde sayfaya not eklenir.
 */
@Component({
  selector: 'app-notes-panel',
  imports: [FormsModule, LocalDatePipe],
  templateUrl: './notes-panel.html',
  styleUrls: ['./panel.css', './notes-panel.css'],
})
export class NotesPanel {
  private readonly api = inject(Api);
  private readonly message = inject(MessageService);

  /** Gösterilen notlar, numara sırasıyla. */
  readonly markups = input.required<Markup[]>();
  /** Önceki sürümlere bırakılmış not sayısı. */
  readonly previousCount = input.required<number>();
  readonly mode = input.required<View>();
  readonly hasBothViews = input.required<boolean>();
  /** Açık dosya ve sürümleri: notun önceki bir sürüme mi bırakıldığı bunlarla bulunur. */
  readonly fileId = input<number>();
  readonly versions = input.required<ProjectFile[]>();
  /** Üst üste açık disiplinler: onlara bırakılan notlar disiplin etiketiyle gösterilir. */
  readonly overlays = input.required<Overlay[]>();
  readonly saving = input.required<boolean>();
  readonly showResolved = model.required<boolean>();
  readonly showPrevious = model.required<boolean>();
  /** PDF görünümünde eklenecek notun sayfası ve metni. */
  readonly pdfPage = model.required<number>();
  readonly noteText = model.required<string>();
  readonly noteSelected = output<Markup>();
  /** PDF görünümündeki "Not ekle". */
  readonly noteSaved = output();
  readonly noteChanged = output<Markup>();
  readonly noteDeleted = output<number>();

  protected readonly t = tv;
  protected readonly tc = t;
  protected readonly markupLabel = markupLabel;
  protected readonly markupIcons = MARKUP_ICONS;
  /** Açıklama yazılan not. */
  protected readonly responding = signal<number | null>(null);
  protected responseText = '';

  protected markerNo(i: Markup) {
    return this.markups().indexOf(i) + 1;
  }

  protected version(i: Markup) {
    return noteVersion(i, this.fileId(), this.versions());
  }

  protected badgeColor(i: Markup) {
    return noteColor(i, this.version(i));
  }

  /** İşaretleme başka bir disipline aitse o disiplinin kısa adı ve rengi (listede gösterilir). */
  protected discipline(i: Markup): { code: string; color: string } | null {
    const o = this.overlays().find((x) => x.file.id === i.fileId);
    return o ? { code: o.file.discipline, color: o.color } : null;
  }

  /** Açıklama yazılmamış ve kapatılmamış işaretleme silinebilir (yazışma kaybolmasın). */
  protected canDelete(i: Markup) {
    return !i.response && !i.isResolved;
  }

  /** Notu kapatır ya da yeniden açar. */
  protected async toggleResolved(i: Markup) {
    try {
      this.noteChanged.emit(await this.api.resolveMarkup(i.id, !i.isResolved));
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
      this.noteChanged.emit(await this.api.respondMarkup(i.id, this.responseText.trim()));
      this.responding.set(null);
      this.message.success(tv('responseSaved'));
    } catch (e) {
      this.message.error(saveErrorText(e));
    }
  }

  protected async deleteMarkup(i: Markup) {
    if (!confirm(tv('confirmDeleteMarkup'))) return;
    try {
      await this.api.deleteMarkup(i.id);
      this.noteDeleted.emit(i.id);
    } catch (e) {
      this.message.error(errorMessage(e));
    }
  }
}
