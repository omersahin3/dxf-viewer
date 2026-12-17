import { Component } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';

/** Uygulama çerçevesi: üst çubuk (marka ve projeler bağlantısı) ve sayfa içeriği. Giriş yoktur; tek kullanıcılıdır. */
@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  styleUrl: './shell.css',
  template: `
    <header class="top-bar">
      <a routerLink="/" class="brand">
        <img src="favicon.svg" alt="" width="28" height="28" />
        <span class="brand-name">DXF Görüntüleyici</span>
      </a>
      <nav>
        <a routerLink="/" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: true }"
          >Projeler</a
        >
      </nav>
      <span class="spacer"></span>
      <span class="small muted hint"
        >DXF ve PDF paftalarını görüntüleme, karşılaştırma ve not alma</span
      >
    </header>
    <main class="content">
      <router-outlet />
    </main>
  `,
})
export class Shell {}
