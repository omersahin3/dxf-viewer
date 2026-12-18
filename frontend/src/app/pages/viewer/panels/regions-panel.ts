import { Component, computed, input, model, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DxfRegion } from '../../../core/models';
import { tv } from '../texts';

/** Çizimdeki kat planları: tıklanan plana gidilir; çok planda adla süzülür. */
@Component({
  selector: 'app-regions-panel',
  imports: [FormsModule],
  templateUrl: './regions-panel.html',
  styleUrls: ['./panel.css', './regions-panel.css'],
})
export class RegionsPanel {
  protected readonly t = tv;
  readonly regions = input.required<DxfRegion[]>();
  readonly selected = input<DxfRegion | null>(null);
  /** Arama metni; üst bileşende tutulur, kart yeniden açılınca korunur. */
  readonly filter = model('');
  readonly regionSelected = output<DxfRegion>();
  /** "Tümü": bütün çizim gösterilir. */
  readonly allShown = output();

  protected readonly filtered = computed(() => {
    const f = this.filter().trim().toLocaleUpperCase('tr-TR');
    const all = this.regions();
    return f ? all.filter((b) => b.name.toLocaleUpperCase('tr-TR').includes(f)) : all;
  });
}
