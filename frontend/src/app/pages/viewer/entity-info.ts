import { DxfData, DxfPick } from '../../core/models';
import { TRUE_COLOR, layerColor, rgbText } from './colors';
import { GRADIENT_NAMES, gradientColor, tintColor } from './hatch';
import { fontLabel } from './text';
import { areaInUnit, areaOnPaper, lengthInUnit, lengthOnPaper, numberText } from './units';

/** DXF türlerinin okunur adları (nesne bilgisi). */
const ENTITY_NAMES: Record<string, string> = {
  LINE: 'Çizgi',
  LWPOLYLINE: 'Çoklu çizgi',
  POLYLINE: 'Çoklu çizgi',
  CIRCLE: 'Çember',
  ARC: 'Yay',
  ELLIPSE: 'Elips',
  SPLINE: 'Eğri (spline)',
  TEXT: 'Yazı',
  MTEXT: 'Çok satırlı yazı',
  ATTRIB: 'Öznitelik',
  POINT: 'Nokta',
  HATCH: 'Tarama',
  SOLID: 'Dolgu (SOLID)',
  WIPEOUT: 'Örtü',
  LEADER: 'Öncü',
  MULTILEADER: 'Çoklu öncü',
  INSERT: 'Blok referansı',
  DIMENSION: 'Ölçü',
  ARC_DIMENSION: 'Yay uzunluğu ölçüsü',
  LARGE_RADIAL_DIMENSION: 'Kırık yarıçap ölçüsü',
  ACAD_TABLE: 'Tablo',
  REGION: 'Bölge',
  '3DSOLID': 'Katı',
  OLE2FRAME: 'OLE nesnesi',
};

export const entityName = (type: string) =>
  ENTITY_NAMES[type] ? `${ENTITY_NAMES[type]} (${type})` : type;

export const pointText = ([x, y]: [number, number]) =>
  `X ${numberText(x, 3)} · Y ${numberText(y, 3)}`;

/** Nesne bilgisi satırı; renk satırında örnek renk kutusu. */
export interface InfoRow {
  label: string;
  value: string;
  swatch?: string;
}

/** Nesne bilgisinin bağlamı: düzende mi, düzenin kağıt birimi, koyu tema. */
export interface InfoContext {
  inLayout: boolean;
  paperUnit: string;
  dark: boolean;
}

/**
 * Tıklanan nesnenin özellikleri: tür, kaynağı, katman, renk, çizgi tipi, kalınlık, saydamlık ve ölçüleri. Düzende
 * kağıttaki nesnenin ölçüleri kağıt biriminde, pencereden seçilen model nesnesininkiler model birimindedir.
 */
export function entityInfoRows(p: DxfPick, d: DxfData, context: InfoContext): InfoRow[] {
  const v = p.entity;
  const onPaper = p.space === 'paper';
  const lengthText = (n: number) =>
    onPaper ? lengthOnPaper(n, context.paperUnit) : lengthInUnit(n, d.unit);
  const layer = d.layers.find((k) => k.name === v.layer);
  const rows: InfoRow[] = [{ label: 'Tür', value: entityName(v.type) }];
  if (context.inLayout)
    rows.push({
      label: 'Bulunduğu yer',
      value: onPaper ? 'Kağıt (düzen)' : 'Model (görünüm penceresinden)',
    });
  const source = p.source;
  if (source?.blockName) rows.push({ label: 'Blok', value: source.blockName });
  else if (source && source.type !== v.type)
    rows.push({ label: 'Parçası olduğu nesne', value: entityName(source.type) });
  rows.push({
    label: 'Katman',
    value: v.layer,
    swatch: layerColor(layer?.color ?? 7, context.dark),
  });

  const color = v.color;
  const own = color != null && (color >= TRUE_COLOR || (color > 0 && color < 256));
  const colorValue = !own
    ? `Katmana göre (${(layer?.color ?? 7) >= TRUE_COLOR ? rgbText(layer!.color) : 'ACI ' + (layer?.color ?? 7)})`
    : color! >= TRUE_COLOR
      ? rgbText(color!)
      : `ACI ${color}`;
  rows.push({
    label: 'Renk',
    value: colorValue,
    swatch: layerColor(own ? color! : (layer?.color ?? 7), context.dark),
  });

  const isText = v.type === 'TEXT' || v.type === 'MTEXT';
  if (!isText && v.type !== 'POINT') {
    rows.push({
      label: 'Çizgi tipi',
      value: v.linetype ?? `Katmana göre (${layer?.linetype ?? 'Continuous'})`,
    });
    const weight = (w: number | null | undefined) =>
      w == null || w < 0
        ? `varsayılan, ${numberText((d.lineweightDefault ?? 25) / 100)} mm`
        : `${numberText(w / 100)} mm`;
    rows.push({
      label: 'Çizgi kalınlığı',
      value:
        v.lineweight == null
          ? `Katmana göre (${weight(layer?.lineweight)})`
          : v.lineweight === -2
            ? 'Bloğa göre'
            : weight(v.lineweight),
    });
  }
  const alpha = v.alpha ?? layer?.alpha;
  if (alpha != null && alpha >= 0)
    rows.push({
      label: 'Saydamlık',
      value: `%${Math.round((1 - alpha / 255) * 100)}${v.alpha == null ? ' (katmana göre)' : ''}`,
    });

  const n = v.points;
  switch (v.type) {
    case 'LINE':
      rows.push(
        { label: 'Başlangıç', value: pointText(n[0]) },
        { label: 'Bitiş', value: pointText(n[n.length - 1]) },
      );
      rows.push({
        label: 'Açı',
        value: `${numberText(((Math.atan2(n[1][1] - n[0][1], n[1][0] - n[0][0]) * 180) / Math.PI + 360) % 360)}°`,
      });
      break;
    case 'CIRCLE':
    case 'ARC':
      rows.push(
        { label: 'Merkez', value: pointText(n[0]) },
        { label: 'Yarıçap', value: lengthText(v.radius ?? 0) },
      );
      if (v.type === 'ARC')
        rows.push({
          label: 'Açılar',
          value: `${numberText(v.startAngle ?? 0)}° – ${numberText(v.endAngle ?? 360)}°`,
        });
      break;
    case 'LWPOLYLINE':
    case 'POLYLINE':
      rows.push(
        { label: 'Köşe sayısı', value: String(n.length) },
        { label: 'Kapalı', value: v.isClosed ? 'Evet' : 'Hayır' },
      );
      if (v.widths?.length === 1) rows.push({ label: 'Genişlik', value: lengthText(v.widths[0]) });
      break;
    case 'HATCH':
    case 'SOLID':
      if (v.gradient) {
        const g = v.gradient;
        const details = [
          GRADIENT_NAMES[g.name] ?? g.name,
          g.angle ? `${numberText(g.angle)}°` : '',
          g.shift ? 'ortalanmamış' : '',
        ];
        rows.push({ label: 'Dolgu', value: `Degrade: ${details.filter(Boolean).join(', ')}` });
        const aci = (c: number) => layerColor(c && c < 256 ? c : (layer?.color ?? 7), context.dark);
        const name = (c: number) =>
          c >= TRUE_COLOR ? rgbText(c) : c > 0 && c < 256 ? `ACI ${c}` : 'Katmana göre';
        rows.push({
          label: 'Degrade rengi 1',
          value: name(g.color1),
          swatch: gradientColor(g.color1, aci),
        });
        if (g.color2 != null)
          rows.push({
            label: 'Degrade rengi 2',
            value: name(g.color2),
            swatch: gradientColor(g.color2, aci),
          });
        else
          rows.push({
            label: 'Degrade rengi 2',
            value: `Tek renk, ${(g.tint ?? 1) >= 0.5 ? 'açık' : 'koyu'} ton`,
            swatch: tintColor(gradientColor(g.color1, aci), g.tint ?? 1),
          });
      } else if (v.pattern) rows.push({ label: 'Desen', value: v.pattern });
      if (v.rings && v.rings.length > 1)
        rows.push({ label: 'Sınır sayısı', value: String(v.rings.length) });
      break;
    default:
      if (isText || v.type === 'POINT') rows.push({ label: 'Konum', value: pointText(n[0]) });
  }
  if (isText) {
    rows.push(
      { label: 'Yazı', value: v.text ?? '' },
      { label: 'Yazı yüksekliği', value: lengthText(v.height ?? 0) },
    );
    if (v.angle) rows.push({ label: 'Açı', value: `${numberText(v.angle)}°` });
    rows.push({
      label: 'Yazı tipi',
      value: [fontLabel(v.font), v.bold ? 'kalın' : '', v.italic ? 'italik' : '']
        .filter(Boolean)
        .join(', '),
    });
  }
  if (p.length != null)
    rows.push({
      label: v.isClosed || v.type === 'CIRCLE' ? 'Çevre' : 'Uzunluk',
      value: lengthText(p.length),
    });
  if (p.area != null)
    rows.push({
      label: 'Alan',
      value: onPaper ? areaOnPaper(p.area, context.paperUnit) : areaInUnit(p.area, d.unit),
    });
  if (source?.handle) rows.push({ label: 'AutoCAD tanıtıcısı', value: source.handle });
  return rows;
}
