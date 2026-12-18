import { DxfComparison } from '../../core/models';
import { tv } from './texts';
import { ChangeKind } from './types';

/** Karşılaştırmadaki değişiklik türleri, gösterge sırasıyla. */
export const CHANGE_KINDS: { readonly kind: ChangeKind; readonly label: string }[] = [
  {
    kind: 'added',
    get label() {
      return tv('changeAdded');
    },
  },
  {
    kind: 'deleted',
    get label() {
      return tv('changeDeleted');
    },
  },
  {
    kind: 'changed',
    get label() {
      return tv('changeChanged');
    },
  },
];

/** Karşılaştırma renkleri: eklenen yeşil, silinen kırmızı, değişen turuncu. */
export const diffColors = (dark: boolean): Record<ChangeKind, string> =>
  dark
    ? { added: '#4ade80', deleted: '#f87171', changed: '#fb923c' }
    : { added: '#16a34a', deleted: '#dc2626', changed: '#ea580c' };

/** Karşılaştırmanın başlığı: aynı paftanın sürümlerinde "v1 → v2", ayrı dosyalarda dosya adları. */
export const comparisonTitle = (f: DxfComparison) =>
  f.sameSheet === false
    ? `${f.before.fileName} → ${f.after.fileName}`
    : `v${f.before.version} → v${f.after.version}`;

/** Gösterge rengi; silinenler çizimdeki gibi kesik görünür. */
export function changeSwatch(kind: ChangeKind, colors: Record<ChangeKind, string>): string {
  const color = colors[kind];
  return kind === 'deleted'
    ? `repeating-linear-gradient(90deg, ${color} 0 4px, transparent 4px 6px)`
    : color;
}

/** Eklenen, silinen ve değişen nesnelerin toplamı. */
export const changeCount = (f: DxfComparison) =>
  f.summary.added + f.summary.deleted + f.summary.changed;

/** Çizimde gösterilemeyen değişikliklerin türleri ve sayıları. */
export const withoutGeometryText = (f: DxfComparison) =>
  f.withoutGeometryTypes.map((t) => `${t.type} ${t.count}`).join(', ');
