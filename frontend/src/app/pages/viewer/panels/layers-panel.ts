import { Component, input, output } from '@angular/core';
import { DxfData } from '../../../core/models';
import { layerColor, prefersDark } from '../colors';
import { tv } from '../texts';

/** Çizimin katmanları: tek tek ya da hepsi birden gösterilir veya gizlenir. */
@Component({
  selector: 'app-layers-panel',
  templateUrl: './layers-panel.html',
  styleUrl: './panel.css',
})
export class LayersPanel {
  protected readonly t = tv;
  readonly layers = input.required<DxfData['layers']>();
  /** Gizli katmanların adları. */
  readonly hidden = input.required<ReadonlySet<string>>();
  readonly layerToggled = output<string>();
  /** "Tümü" (true) ya da "Hiçbiri" (false). */
  readonly allToggled = output<boolean>();

  private readonly dark = prefersDark();

  protected color(color: number) {
    return layerColor(color, this.dark);
  }
}
