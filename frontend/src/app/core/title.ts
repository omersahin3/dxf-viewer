import { effect, inject, Injectable, signal } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { RouterStateSnapshot, TitleStrategy } from '@angular/router';
import { t } from './i18n';

/** Rotalardaki title değeri: sayfa adının metin anahtarı. */
export type PageTitle = 'titleProjects' | 'titleProject' | 'titleSheet';

/** Pencere başlığı "Sayfa · Uygulama" biçiminde, seçili dilde; dil değişince yenilenir. */
@Injectable({ providedIn: 'root' })
export class LocalizedTitleStrategy extends TitleStrategy {
  private readonly title = inject(Title);
  private readonly page = signal<PageTitle | undefined>(undefined);

  constructor() {
    super();
    effect(() => {
      const page = this.page();
      this.title.setTitle(page ? `${t(page)} · ${t('appName')}` : t('appName'));
    });
  }

  override updateTitle(snapshot: RouterStateSnapshot): void {
    this.page.set(this.buildTitle(snapshot) as PageTitle | undefined);
  }
}
