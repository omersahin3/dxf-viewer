import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Api } from '../core/api';
import { LocalDatePipe } from '../core/format';
import { errorMessage } from '../core/http';
import { MessageService } from '../core/messages';
import { Project } from '../core/models';

/** Projeler: listeleme, yeni proje, yeniden adlandırma ve silme. */
@Component({
  selector: 'app-projects',
  imports: [FormsModule, RouterLink, LocalDatePipe],
  styleUrl: './projects.css',
  template: `
    <div class="page-header">
      <div>
        <h1>Projeler</h1>
        <p>
          Bir proje açıp DXF ya da PDF paftalarını sürükleyin; sürümleri karşılaştırın, disiplinleri
          üst üste açın, not bırakın.
        </p>
      </div>
      <form class="row" (ngSubmit)="create()">
        <input
          type="text"
          [(ngModel)]="newName"
          name="name"
          placeholder="Yeni proje adı"
          aria-label="Yeni proje adı"
          maxlength="200"
          style="width: 260px"
        />
        <button class="btn primary" type="submit" [disabled]="busy() || !newName.trim()">
          ＋ Proje oluştur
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
        <h2 id="tool-title">DXF → PDF/A-3 paketleyici</h2>
        <p>
          DXF çizimlerini arşive uygun PDF/A-3 paftalarına dönüştürür. DXF belgenin içine kayıpsız
          gömülür; üretilen PDF'i bir projeye yükleyince görüntüleyici çizimi ondan açar.
        </p>
        <ul class="tool-features">
          <li>Kayıpsız DXF gömme</li>
          <li>Pafta pafta, katmanlarıyla</li>
          <li>SHA-256 ile doğrulama</li>
          <li>Dosyalar bilgisayardan çıkmaz</li>
        </ul>
      </div>
      <a class="btn primary" href="/tools/dxf-pdfa.html" target="_blank" rel="noopener">
        Paketleyiciyi aç <span aria-hidden="true">↗</span>
      </a>
    </section>

    @if (error()) {
      <div class="box error">{{ error() }}</div>
    } @else if (!projects()) {
      <div class="loading">Yükleniyor</div>
    } @else {
      <div class="card">
        <div class="card-body compact scroll-x">
          <table class="data-table">
            <thead>
              <tr>
                <th>Proje</th>
                <th class="numeric">Pafta</th>
                <th>Son değişiklik</th>
                <th>Oluşturma</th>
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
                          aria-label="Proje adı"
                          maxlength="200"
                          style="width: 320px"
                        />
                        <button
                          class="btn small primary"
                          type="submit"
                          [disabled]="!editName.trim()"
                        >
                          Kaydet
                        </button>
                        <button class="btn small" type="button" (click)="editing.set(null)">
                          Vazgeç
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
                      title="Yeniden adlandır"
                    >
                      ✎
                    </button>
                    <button
                      class="btn small ghost danger"
                      (click)="remove(p); $event.stopPropagation()"
                      title="Projeyi sil"
                    >
                      ✕
                    </button>
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="5">
                    <div class="empty">Henüz proje yok. Yukarıdan bir proje oluşturun.</div>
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
    if (
      !confirm(
        `"${p.name}" projesi bütün dosyaları, sürümleri ve notlarıyla silinsin mi? Bu işlem geri alınamaz.`,
      )
    )
      return;
    try {
      await this.api.deleteProject(p.id);
      this.message.success(`${p.name} silindi.`);
      await this.load();
    } catch (e) {
      this.message.error(errorMessage(e));
    }
  }
}
