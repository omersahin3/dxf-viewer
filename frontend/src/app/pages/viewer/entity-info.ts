import { Lang, pick } from '../../core/i18n';
import { DxfData, DxfPick } from '../../core/models';
import { TRUE_COLOR, layerColor, rgbText } from './colors';
import { GRADIENT_NAMES, gradientColor, tintColor } from './hatch';
import { fontLabel } from './text';
import { tv } from './texts';
import { areaInUnit, areaOnPaper, lengthInUnit, lengthOnPaper, numberText } from './units';

/** DXF türlerinin okunur adları (nesne bilgisi). */
const ENTITY_NAMES: Record<string, Record<Lang, string>> = {
  LINE: { tr: 'Çizgi', en: 'Line' },
  LWPOLYLINE: { tr: 'Çoklu çizgi', en: 'Polyline' },
  POLYLINE: { tr: 'Çoklu çizgi', en: 'Polyline' },
  CIRCLE: { tr: 'Çember', en: 'Circle' },
  ARC: { tr: 'Yay', en: 'Arc' },
  ELLIPSE: { tr: 'Elips', en: 'Ellipse' },
  SPLINE: { tr: 'Eğri', en: 'Spline' },
  TEXT: { tr: 'Yazı', en: 'Text' },
  MTEXT: { tr: 'Çok satırlı yazı', en: 'Multiline text' },
  ATTRIB: { tr: 'Öznitelik', en: 'Attribute' },
  POINT: { tr: 'Nokta', en: 'Point' },
  HATCH: { tr: 'Tarama', en: 'Hatch' },
  SOLID: { tr: 'Dolgu', en: 'Solid fill' },
  WIPEOUT: { tr: 'Örtü', en: 'Wipeout' },
  LEADER: { tr: 'Öncü', en: 'Leader' },
  MULTILEADER: { tr: 'Çoklu öncü', en: 'Multileader' },
  INSERT: { tr: 'Blok referansı', en: 'Block reference' },
  DIMENSION: { tr: 'Ölçü', en: 'Dimension' },
  ARC_DIMENSION: { tr: 'Yay uzunluğu ölçüsü', en: 'Arc length dimension' },
  LARGE_RADIAL_DIMENSION: { tr: 'Kırık yarıçap ölçüsü', en: 'Jogged radius dimension' },
  ACAD_TABLE: { tr: 'Tablo', en: 'Table' },
  REGION: { tr: 'Bölge', en: 'Region' },
  '3DSOLID': { tr: 'Katı', en: 'Solid' },
  OLE2FRAME: { tr: 'OLE nesnesi', en: 'OLE object' },
};

/** DXF türünün okunur adı ve DXF adı; bilinmeyen tür olduğu gibi. */
export const entityName = (type: string) =>
  ENTITY_NAMES[type] ? `${pick(ENTITY_NAMES[type])} (${type})` : type;

export const pointText = ([x, y]: [number, number]) =>
  `X ${numberText(x, 3)} · Y ${numberText(y, 3)}`;

/** Nesne bilgisi satırı; renk satırında örnek renk kutusu. */
export interface InfoRow {
  label: string;
  value: string;
  swatch?: string;
  /** Yazının kendisi: uzun ve çok satırlı olabilir, panelde satır kaydırmayla gösterilir. */
  isText?: boolean;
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
  const rows: InfoRow[] = [{ label: tv('infoType'), value: entityName(v.type) }];
  if (context.inLayout)
    rows.push({
      label: tv('infoPlace'),
      value: onPaper ? tv('infoOnPaper') : tv('infoInModel'),
    });
  const source = p.source;
  if (source?.blockName) rows.push({ label: tv('infoBlock'), value: source.blockName });
  else if (source && source.type !== v.type)
    rows.push({ label: tv('infoPartOf'), value: entityName(source.type) });
  rows.push({
    label: tv('infoLayer'),
    value: v.layer,
    swatch: layerColor(layer?.color ?? 7, context.dark),
  });

  const color = v.color;
  const own = color != null && (color >= TRUE_COLOR || (color > 0 && color < 256));
  const colorValue = !own
    ? tv('byLayerValue', {
        value:
          (layer?.color ?? 7) >= TRUE_COLOR ? rgbText(layer!.color) : 'ACI ' + (layer?.color ?? 7),
      })
    : color! >= TRUE_COLOR
      ? rgbText(color!)
      : `ACI ${color}`;
  rows.push({
    label: tv('infoColor'),
    value: colorValue,
    swatch: layerColor(own ? color! : (layer?.color ?? 7), context.dark),
  });

  const isText = v.type === 'TEXT' || v.type === 'MTEXT';
  if (!isText && v.type !== 'POINT') {
    rows.push({
      label: tv('infoLinetype'),
      value: v.linetype ?? tv('byLayerValue', { value: layer?.linetype ?? 'Continuous' }),
    });
    const weight = (w: number | null | undefined) =>
      w == null || w < 0
        ? tv('lineweightDefault', { value: numberText((d.lineweightDefault ?? 25) / 100) })
        : `${numberText(w / 100)} mm`;
    rows.push({
      label: tv('infoLineweight'),
      value:
        v.lineweight == null
          ? tv('byLayerValue', { value: weight(layer?.lineweight) })
          : v.lineweight === -2
            ? tv('byBlock')
            : weight(v.lineweight),
    });
  }
  const alpha = v.alpha ?? layer?.alpha;
  if (alpha != null && alpha >= 0)
    rows.push({
      label: tv('infoTransparency'),
      value: tv(v.alpha == null ? 'transparencyByLayer' : 'transparencyValue', {
        value: Math.round((1 - alpha / 255) * 100),
      }),
    });

  const n = v.points;
  switch (v.type) {
    case 'LINE':
      rows.push(
        { label: tv('infoStart'), value: pointText(n[0]) },
        { label: tv('infoEnd'), value: pointText(n[n.length - 1]) },
      );
      rows.push({
        label: tv('infoAngle'),
        value: `${numberText(((Math.atan2(n[1][1] - n[0][1], n[1][0] - n[0][0]) * 180) / Math.PI + 360) % 360)}°`,
      });
      break;
    case 'CIRCLE':
    case 'ARC':
      rows.push(
        { label: tv('infoCenter'), value: pointText(n[0]) },
        { label: tv('infoRadius'), value: lengthText(v.radius ?? 0) },
      );
      if (v.type === 'ARC')
        rows.push({
          label: tv('infoAngles'),
          value: `${numberText(v.startAngle ?? 0)}° – ${numberText(v.endAngle ?? 360)}°`,
        });
      break;
    case 'LWPOLYLINE':
    case 'POLYLINE':
      rows.push(
        { label: tv('infoVertices'), value: String(n.length) },
        { label: tv('infoClosed'), value: v.isClosed ? tv('yes') : tv('no') },
      );
      if (v.widths?.length === 1)
        rows.push({ label: tv('infoWidth'), value: lengthText(v.widths[0]) });
      break;
    case 'HATCH':
    case 'SOLID':
      if (v.gradient) {
        const g = v.gradient;
        const details = [
          GRADIENT_NAMES[g.name] ? pick(GRADIENT_NAMES[g.name]) : g.name,
          g.angle ? `${numberText(g.angle)}°` : '',
          g.shift ? tv('gradientNotCentered') : '',
        ];
        rows.push({
          label: tv('infoFill'),
          value: tv('gradientFill', { details: details.filter(Boolean).join(', ') }),
        });
        const aci = (c: number) => layerColor(c && c < 256 ? c : (layer?.color ?? 7), context.dark);
        const name = (c: number) =>
          c >= TRUE_COLOR ? rgbText(c) : c > 0 && c < 256 ? `ACI ${c}` : tv('byLayer');
        rows.push({
          label: tv('gradientColor1'),
          value: name(g.color1),
          swatch: gradientColor(g.color1, aci),
        });
        if (g.color2 != null)
          rows.push({
            label: tv('gradientColor2'),
            value: name(g.color2),
            swatch: gradientColor(g.color2, aci),
          });
        else
          rows.push({
            label: tv('gradientColor2'),
            value: tv((g.tint ?? 1) >= 0.5 ? 'gradientLight' : 'gradientDark'),
            swatch: tintColor(gradientColor(g.color1, aci), g.tint ?? 1),
          });
      } else if (v.pattern) rows.push({ label: tv('infoPattern'), value: v.pattern });
      if (v.rings && v.rings.length > 1)
        rows.push({ label: tv('infoBoundaries'), value: String(v.rings.length) });
      break;
    default:
      if (isText || v.type === 'POINT')
        rows.push({ label: tv('infoPosition'), value: pointText(n[0]) });
  }
  if (isText) {
    rows.push(
      { label: tv('infoText'), value: v.text ?? '', isText: true },
      { label: tv('infoTextHeight'), value: lengthText(v.height ?? 0) },
    );
    if (v.angle) rows.push({ label: tv('infoAngle'), value: `${numberText(v.angle)}°` });
    rows.push({
      label: tv('infoFont'),
      value: [fontLabel(v.font), v.bold ? tv('fontBold') : '', v.italic ? tv('fontItalic') : '']
        .filter(Boolean)
        .join(', '),
    });
  }
  if (p.length != null)
    rows.push({
      label: v.isClosed || v.type === 'CIRCLE' ? tv('infoPerimeter') : tv('infoLength'),
      value: lengthText(p.length),
    });
  if (p.area != null)
    rows.push({
      label: tv('infoArea'),
      value: onPaper ? areaOnPaper(p.area, context.paperUnit) : areaInUnit(p.area, d.unit),
    });
  if (source?.handle) rows.push({ label: tv('infoHandle'), value: source.handle });
  return rows;
}
