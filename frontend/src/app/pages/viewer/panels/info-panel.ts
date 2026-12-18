import { Component, input, output } from '@angular/core';
import { DxfPick } from '../../../core/models';
import { InfoRow } from '../entity-info';
import { tv } from '../texts';

/** Bilgi aracıyla tıklanan nesnenin özellikleri (REQ-M05-23). */
@Component({
  selector: 'app-info-panel',
  templateUrl: './info-panel.html',
  styleUrls: ['./panel.css', './info-panel.css'],
})
export class InfoPanel {
  /** Tıklanan nesne; "none": tıklanan yerde nesne yok. */
  readonly pick = input.required<DxfPick | 'none'>();
  readonly rows = input.required<InfoRow[]>();
  /** Seçim kaldırıldı. */
  readonly closed = output();

  protected readonly t = tv;
}
