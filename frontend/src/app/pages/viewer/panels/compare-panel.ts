import { Component, input, output } from '@angular/core';
import { DxfComparison } from '../../../core/models';
import {
  CHANGE_KINDS,
  changeCount,
  changeSwatch,
  comparisonTitle,
  withoutGeometryText,
} from '../diff';
import { tv } from '../texts';
import { ChangeKind } from '../types';
import { formatNumber } from '../units';

/**
 * Sürüm ya da dosya karşılaştırmasının özeti (EPYS-0019): değişiklik türlerinin sayıları ve görünürlüğü, değişiklik
 * alanları arasında gezinme.
 */
@Component({
  selector: 'app-compare-panel',
  templateUrl: './compare-panel.html',
  styleUrls: ['./panel.css', './compare-panel.css'],
})
export class ComparePanel {
  readonly comparison = input.required<DxfComparison>();
  /** Çizimde gösterilen değişiklik türleri. */
  readonly shown = input.required<Record<ChangeKind, boolean>>();
  /** Seçili değişiklik alanı; -1: seçili değil. */
  readonly areaIndex = input.required<number>();
  readonly colors = input.required<Record<ChangeKind, string>>();
  /** Karşılaştırma kapatıldı. */
  readonly closed = output();
  readonly kindToggled = output<ChangeKind>();
  readonly areaSelected = output<number>();

  protected readonly t = tv;
  protected readonly changeKinds = CHANGE_KINDS;
  protected readonly title = comparisonTitle;
  protected readonly changeCount = changeCount;
  protected readonly withoutGeometryText = withoutGeometryText;
  protected readonly formatNumber = formatNumber;

  protected swatch(kind: ChangeKind) {
    return changeSwatch(kind, this.colors());
  }

  /** Önceki ya da sonraki değişiklik alanı; seçili alan yokken ilk ya da son alandan başlar. */
  protected nextArea(step: number) {
    const n = this.comparison().areas.length;
    if (n)
      this.areaSelected.emit(
        ((((this.areaIndex() < 0 && step < 0 ? 0 : this.areaIndex()) + step) % n) + n) % n,
      );
  }
}
