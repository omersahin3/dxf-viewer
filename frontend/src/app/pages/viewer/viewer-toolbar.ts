import { Component, input, model, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MarkupKind, ProjectFile } from '../../core/models';
import { MARKUP_COLORS, MARKUP_TOOLS } from './markup-shapes';
import { SNAP_KINDS, SnapKind } from './snap';
import { tv } from './texts';
import { Tool, View } from './types';

/**
 * Çizim kartının araç çubuğu: DXF/PDF görünümü, ölçüm ve işaretleme araçları, nesneye yakalama, yakınlaştırma, çizgi
 * kalınlıkları, karşılaştırılacak sürüm ve tam ekran. Durumu görüntüleyici tutar; çubuk yalnızca gösterir ve bildirir.
 */
@Component({
  selector: 'app-viewer-toolbar',
  imports: [FormsModule],
  templateUrl: './viewer-toolbar.html',
  styleUrl: './viewer-toolbar.css',
})
export class ViewerToolbar {
  readonly mode = input.required<View>();
  /** Hem DXF hem PDF/A görünümü olan dosya: görünüm seçici gösterilir. */
  readonly hasBothViews = input.required<boolean>();
  /** DXF çizimi yüklendi mi. */
  readonly hasDxf = input.required<boolean>();
  /** Kağıt alanı düzeni açık: işaretleme ve karşılaştırma gösterilmez. */
  readonly inLayout = input.required<boolean>();
  readonly tool = input.required<Tool>();
  readonly snapOn = input.required<boolean>();
  readonly snapKinds = input.required<ReadonlySet<SnapKind>>();
  readonly lineweightsShown = input.required<boolean>();
  /** Açık dosya; sürüm listesinde kendisi gösterilmez. */
  readonly fileId = input<number>();
  /** Bu paftanın DXF çizimi olan sürümleri. */
  readonly comparableVersions = input.required<readonly ProjectFile[]>();
  /** Karşılaştırılabilecek öteki dosyalar. */
  readonly otherComparables = input.required<readonly ProjectFile[]>();
  /** Karşılaştırılan dosya; null: karşılaştırma yok. */
  readonly comparisonId = input.required<number | null>();
  /** Karşılaştırma sonucu bekleniyor. */
  readonly comparing = input.required<boolean>();
  readonly fullscreen = input.required<boolean>();
  readonly markupKind = input.required<MarkupKind>();
  readonly markupColor = model.required<string>();

  readonly viewSwitched = output<View>();
  readonly toolSelected = output<Tool>();
  readonly snapToggled = output();
  readonly snapKindToggled = output<SnapKind>();
  /** Yakınlaştırma çarpanı (büyütmede 1'den büyük). */
  readonly zoomed = output<number>();
  readonly fitRequested = output();
  readonly lineweightsToggled = output();
  /** Karşılaştırılacak dosya; null: karşılaştırma kapatıldı. */
  readonly compared = output<number | null>();
  readonly fullscreenToggled = output();
  readonly markupKindSelected = output<MarkupKind>();

  protected readonly t = tv;
  protected readonly snapKindList = SNAP_KINDS;
  protected readonly markupTools = MARKUP_TOOLS;
  protected readonly markupColors = MARKUP_COLORS;
}
