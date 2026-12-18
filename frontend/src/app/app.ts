import { Component, effect } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { lang } from './core/i18n';
import { Messages } from './core/messages';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, Messages],
  template: `<router-outlet /><app-messages />`,
})
export class App {
  constructor() {
    // Ekran okuyucular ve tarayıcının yazım/çeviri önerileri için sayfanın dili.
    effect(() => (document.documentElement.lang = lang()));
  }
}
