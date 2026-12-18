import { Component } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { lang, LANGS, setLang, t } from '../core/i18n';

/**
 * Uygulama çerçevesi: üst çubuk (marka, projeler bağlantısı ve dil seçimi) ve sayfa içeriği. Giriş yoktur; tek
 * kullanıcılıdır.
 */
@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  styleUrl: './shell.css',
  template: `
    <header class="top-bar">
      <a routerLink="/" class="brand">
        <img src="favicon.svg" alt="" width="28" height="28" />
        <span class="brand-name">{{ t('appName') }}</span>
      </a>
      <nav>
        <a routerLink="/" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: true }">{{
          t('navProjects')
        }}</a>
      </nav>
      <span class="spacer"></span>
      <span class="small muted hint">{{ t('appTagline') }}</span>
      <div class="lang" role="group" [attr.aria-label]="t('language')">
        @for (l of langs; track l) {
          <button
            type="button"
            [class.active]="lang() === l"
            [attr.aria-pressed]="lang() === l"
            [attr.lang]="l"
            [title]="l === 'tr' ? 'Türkçe' : 'English'"
            (click)="setLang(l)"
          >
            {{ l.toUpperCase() }}
          </button>
        }
      </div>
    </header>
    <main class="content">
      <router-outlet />
    </main>
  `,
})
export class Shell {
  protected readonly t = t;
  protected readonly lang = lang;
  protected readonly langs = LANGS;
  protected readonly setLang = setLang;
}
