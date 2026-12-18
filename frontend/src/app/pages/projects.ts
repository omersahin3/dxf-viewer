import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Api } from '../core/api';
import { LocalDatePipe } from '../core/format';
import { errorMessage } from '../core/http';
import { defineTexts, t } from '../core/i18n';
import { MessageService } from '../core/messages';
import { Project } from '../core/models';

const tp = defineTexts({
  intro: {
    tr: 'Bir proje açıp DXF ya da PDF paftalarını sürükleyin; sürümleri karşılaştırın, disiplinleri üst üste açın, not bırakın.',
    en: 'Open a project and drag DXF or PDF sheets into it; compare versions, overlay disciplines and leave notes.',
  },
  newProject: { tr: 'Yeni proje adı', en: 'New project name' },
  create: { tr: '＋ Proje oluştur', en: '＋ Create project' },
  toolTitle: { tr: 'DXF → PDF/A-3 paketleyici', en: 'DXF → PDF/A-3 packager' },
  toolText: {
    tr: "DXF çizimlerini arşive uygun PDF/A-3 paftalarına dönüştürür. DXF belgenin içine kayıpsız gömülür; üretilen PDF'i bir projeye yükleyince görüntüleyici çizimi ondan açar.",
    en: 'Turns DXF drawings into archival PDF/A-3 sheets. The DXF is embedded in the document losslessly; when you upload the PDF to a project, the viewer opens the drawing from it.',
  },
  toolLossless: { tr: 'Kayıpsız DXF gömme', en: 'Lossless DXF embedding' },
  toolSheets: { tr: 'Pafta pafta, katmanlarıyla', en: 'Sheet by sheet, with layers' },
  toolVerify: { tr: 'SHA-256 ile doğrulama', en: 'SHA-256 verification' },
  toolLocal: { tr: 'Dosyalar bilgisayardan çıkmaz', en: 'Files never leave your computer' },
  toolOpen: { tr: 'Paketleyiciyi aç', en: 'Open the packager' },
  colProject: { tr: 'Proje', en: 'Project' },
  colSheets: { tr: 'Pafta', en: 'Sheets' },
  colUpdated: { tr: 'Son değişiklik', en: 'Last change' },
  colCreated: { tr: 'Oluşturma', en: 'Created' },
  deleteProject: { tr: 'Projeyi sil', en: 'Delete project' },
  empty: {
    tr: 'Henüz proje yok. Yukarıdan bir proje oluşturun.',
    en: 'No projects yet. Create one above.',
  },
  confirmDelete: {
    tr: '"{name}" projesi bütün dosyaları, sürümleri ve notlarıyla silinsin mi? Bu işlem geri alınamaz.',
    en: 'Delete the project "{name}" with all its files, versions and notes? This cannot be undone.',
  },
  deleted: { tr: '{name} silindi.', en: '{name} was deleted.' },
});

/** Projeler: listeleme, yeni proje, yeniden adlandırma ve silme. */
@Component({
  selector: 'app-projects',
  imports: [FormsModule, RouterLink, LocalDatePipe],
  styleUrl: './projects.css',
  template: `
    <div class="page-header">
      <div>
        <h1>{{ t('titleProjects') }}</h1>
        <p>{{ tp('intro') }}</p>
      </div>
      <form class="row" (ngSubmit)="create()">
        <input
          type="text"
          [(ngModel)]="newName"
          name="name"
          [placeholder]="tp('newProject')"
          [attr.aria-label]="tp('newProject')"
          maxlength="200"
          style="width: 260px"
        />
        <button class="btn primary" type="submit" [disabled]="busy() || !newName.trim()">
          {{ tp('create') }}
        </button>
      </form>
    </div>

    <section class="card tool-card" aria-labelledby="tool-title">
      <div class="tool-icon" aria-hidden="true">
        <svg
          width="32"
          height="32"
          viewBox="6.5 6 24 24"
          fill="none"
          stroke="currentColor"
          stroke-linejoin="round"
        >
          <path
            d="M11 8h10l6 6v13a1.5 1.5 0 0 1-1.5 1.5h-14A1.5 1.5 0 0 1 10 27V9.5A1.5 1.5 0 0 1 11 8z"
            stroke-width="1.8"
          />
          <path d="M21 8v6h6" stroke-width="1.8" />
          <path d="M13.5 17.5h6v6h-6zM19.5 20.5h4" stroke-width="1.5" />
        </svg>
      </div>
      <div class="tool-text">
        <h2 id="tool-title">{{ tp('toolTitle') }}</h2>
        <p>{{ tp('toolText') }}</p>
        <ul class="tool-features">
          <li>{{ tp('toolLossless') }}</li>
          <li>{{ tp('toolSheets') }}</li>
          <li>{{ tp('toolVerify') }}</li>
          <li>{{ tp('toolLocal') }}</li>
        </ul>
      </div>
      <a class="btn primary" href="/tools/dxf-pdfa.html" target="_blank" rel="noopener">
        {{ tp('toolOpen') }} <span aria-hidden="true">↗</span>
      </a>
    </section>

    @if (error()) {
      <div class="box error">{{ error() }}</div>
    } @else if (!projects()) {
      <div class="loading">{{ t('loading') }}</div>
    } @else {
      <div class="card">
        <div class="card-body compact scroll-x">
          <table class="data-table">
            <thead>
              <tr>
                <th>{{ tp('colProject') }}</th>
                <th class="numeric">{{ tp('colSheets') }}</th>
                <th>{{ tp('colUpdated') }}</th>
                <th>{{ tp('colCreated') }}</th>
                <th></th>
              </tr>
            </thead>
            <tbody>
              @for (p of projects(); track p.id) {
                <tr class="clickable" (click)="open(p)">
                  <td>
                    @if (editing() === p.id) {
                      <!-- Yalnızca tıklamanın satırdaki projeyi açmasını engeller. -->
                      <!-- eslint-disable-next-line @angular-eslint/template/click-events-have-key-events -->
                      <form class="row" (ngSubmit)="rename(p)" (click)="$event.stopPropagation()">
                        <input
                          type="text"
                          [(ngModel)]="editName"
                          name="edit"
                          [attr.aria-label]="t('projectName')"
                          maxlength="200"
                          style="width: 320px"
                        />
                        <button
                          class="btn small primary"
                          type="submit"
                          [disabled]="!editName.trim()"
                        >
                          {{ t('save') }}
                        </button>
                        <button class="btn small" type="button" (click)="editing.set(null)">
                          {{ t('cancel') }}
                        </button>
                      </form>
                    } @else {
                      <a
                        class="bold"
                        [routerLink]="['/projects', p.id]"
                        (click)="$event.stopPropagation()"
                        >{{ p.name }}</a
                      >
                    }
                  </td>
                  <td class="numeric">{{ p.fileCount }}</td>
                  <td class="small">{{ p.updatedAt | localDate: true }}</td>
                  <td class="small muted">{{ p.createdAt | localDate }}</td>
                  <td class="right nowrap">
                    <button
                      class="btn small ghost"
                      (click)="startRename(p); $event.stopPropagation()"
                      [title]="t('rename')"
                    >
                      ✎
                    </button>
                    <button
                      class="btn small ghost danger"
                      (click)="remove(p); $event.stopPropagation()"
                      [title]="tp('deleteProject')"
                    >
                      ✕
                    </button>
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="5">
                    <div class="empty">{{ tp('empty') }}</div>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </div>
    }
  `,
})
export class Projects implements OnInit {
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  private readonly message = inject(MessageService);

  protected readonly t = t;
  protected readonly tp = tp;
  protected readonly projects = signal<Project[] | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly editing = signal<number | null>(null);
  protected newName = '';
  protected editName = '';

  ngOnInit() {
    return this.load();
  }

  private async load() {
    try {
      this.projects.set(await this.api.projects());
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected open(p: Project) {
    if (this.editing() !== p.id) void this.router.navigate(['/projects', p.id]);
  }

  protected async create() {
    if (!this.newName.trim()) return;
    this.busy.set(true);
    try {
      const p = await this.api.createProject(this.newName.trim());
      this.newName = '';
      await this.router.navigate(['/projects', p.id]);
    } catch (e) {
      this.message.error(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected startRename(p: Project) {
    this.editName = p.name;
    this.editing.set(p.id);
  }

  protected async rename(p: Project) {
    try {
      await this.api.renameProject(p.id, this.editName.trim());
      this.editing.set(null);
      await this.load();
    } catch (e) {
      this.message.error(errorMessage(e));
    }
  }

  protected async remove(p: Project) {
    if (!confirm(tp('confirmDelete', { name: p.name }))) return;
    try {
      await this.api.deleteProject(p.id);
      this.message.success(tp('deleted', { name: p.name }));
      await this.load();
    } catch (e) {
      this.message.error(errorMessage(e));
    }
  }
}
