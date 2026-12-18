import { Component, input, output } from '@angular/core';
import { ProjectFile } from '../../../core/models';
import { disciplineLabel, Overlay } from '../disciplines';
import { tv } from '../texts';

/** Açık projenin disiplin görünümü: görünür mü, opaklığı, kendi renkleriyle mi çizilir. */
export interface MainStyle {
  visible: boolean;
  opacity: number;
  ownColors: boolean;
}

/**
 * Disiplinleri üst üste açma (REQ-M05-24, KH-11): projenin öteki disiplin paftaları bu çizimin üzerine eklenir,
 * her birinin görünürlüğü ve opaklığı ayarlanır.
 */
@Component({
  selector: 'app-disciplines-panel',
  templateUrl: './disciplines-panel.html',
  styleUrls: ['./panel.css', './disciplines-panel.css'],
})
export class DisciplinesPanel {
  /** Açık dosya. */
  readonly file = input.required<ProjectFile>();
  /** Açık dosyanın disiplin rengi. */
  readonly mainColor = input.required<string>();
  readonly mainStyle = input.required<MainStyle>();
  readonly overlays = input.required<Overlay[]>();
  /** Eklenebilecek disiplin dosyaları. */
  readonly candidates = input.required<ProjectFile[]>();
  /** Belge türü kodlarının adları. */
  readonly names = input.required<Map<string, string>>();
  readonly added = output<number>();
  readonly mainChanged = output<Partial<MainStyle>>();
  readonly overlayChanged = output<{ id: number; change: Partial<Overlay> }>();
  readonly fitRequested = output<Overlay>();
  readonly removed = output<number>();

  protected readonly t = tv;

  protected name(f: ProjectFile) {
    return disciplineLabel(f, this.names());
  }
}
