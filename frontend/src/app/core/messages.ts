import { Component, inject, Injectable, signal } from '@angular/core';

export interface Message {
  id: number;
  text: string;
  type: 'info' | 'success' | 'error';
}

/** Ekranın köşesinde kısa süreli görünen işlem sonucu mesajları. */
@Injectable({ providedIn: 'root' })
export class MessageService {
  private counter = 0;
  readonly list = signal<Message[]>([]);

  show(
    text: string,
    type: Message['type'] = 'info',
    durationMs = type === 'error' ? 7000 : 4000,
  ): void {
    const m = { id: ++this.counter, text, type };
    // Ekranı kaplamaması için en fazla üç mesaj görünür; yenisi en eskisini çıkarır.
    this.list.update((l) => [...l.slice(-2), m]);
    setTimeout(() => this.close(m.id), durationMs);
  }
  success = (text: string) => this.show(text, 'success');
  error = (text: string) => this.show(text, 'error');
  close = (id: number) => this.list.update((l) => l.filter((x) => x.id !== id));
}

@Component({
  selector: 'app-messages',
  template: `
    <div class="toast-area" role="status" aria-live="polite">
      @for (m of messages.list(); track m.id) {
        <!-- Bildirim kendiliğinden kapanır; tıklama yalnızca erken kapatma kolaylığıdır. -->
        <!-- eslint-disable-next-line @angular-eslint/template/click-events-have-key-events, @angular-eslint/template/interactive-supports-focus -->
        <div class="toast {{ m.type }}" (click)="messages.close(m.id)">{{ m.text }}</div>
      }
    </div>
  `,
})
export class Messages {
  protected readonly messages = inject(MessageService);
}
