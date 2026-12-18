import { locale, t } from '../../core/i18n';

/** Sayının seçili dildeki gösterimi, en çok `digits` ondalıkla. */
export const numberText = (n: number, digits = 2) =>
  n.toLocaleString(locale(), { maximumFractionDigits: digits });

/** Sayının seçili dildeki gösterimi (adetler: binlik ayraçlı). */
export const formatNumber = (n: number) => n.toLocaleString(locale());

/** Çizim biriminin adı (DXF $INSUNITS: 4 mm, 5 cm, 6 m); birim verilmemişse metre, tanınmayan birimde "birim". */
export const unitLabel = (unit: number | null | undefined) =>
  ({ 4: 'mm', 5: 'cm', 6: 'm' })[unit ?? 6] ?? t('unit');

/** Uzunluk, çizim biriminde. */
export const lengthInUnit = (n: number, unit: number | null | undefined) =>
  `${numberText(n)} ${unitLabel(unit)}`;

/**
 * Alan: çizim birimi mm, cm ya da m ise metrekare (mm ve cm'de birimin karesi de yanında); başka birimde birimin
 * karesi. `short` çizim üzerindeki etiket için yalnızca ilk değer.
 */
export function areaInUnit(a: number, unit: number | null | undefined, short = false) {
  const perSquareMeter = ({ 4: 1e6, 5: 1e4, 6: 1 } as Record<number, number>)[unit ?? 6];
  if (!perSquareMeter) return `${numberText(a)} ${unitLabel(unit)}²`;
  const meters = `${numberText(a / perSquareMeter)} m²`;
  return perSquareMeter === 1 || short
    ? meters
    : `${meters} (${numberText(a, 0)} ${unitLabel(unit)}²)`;
}

/** Uzunluk, düzenin kağıt biriminde (mm ya da inç). */
export const lengthOnPaper = (n: number, paperUnit: string) => `${numberText(n)} ${paperUnit}`;

/** Alan, düzenin kağıt biriminin karesinde. */
export const areaOnPaper = (a: number, paperUnit: string) => `${numberText(a)} ${paperUnit}²`;
