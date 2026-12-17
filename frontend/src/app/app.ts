import { Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { Messages } from './core/messages';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, Messages],
  template: `<router-outlet /><app-messages />`,
})
export class App {}
