import { DxfData, ProjectFile } from '../../core/models';

/** Disiplin renkleri (belge türü koduna göre), koyu ve açık zeminde okunur tonlarla; listede olmayan türler ek renklerden. */
export const DISCIPLINE_COLORS: Record<'dark' | 'light', Record<string, string>> = {
  dark: {
    MIM: '#f87171',
    STA: '#60a5fa',
    ELK: '#fbbf24',
    MEK: '#4ade80',
    VAZ: '#c084fc',
    APL: '#22d3ee',
    DIG: '#fb923c',
  },
  light: {
    MIM: '#dc2626',
    STA: '#2563eb',
    ELK: '#b45309',
    MEK: '#15803d',
    VAZ: '#7e22ce',
    APL: '#0e7490',
    DIG: '#c2410c',
  },
};
export const EXTRA_DISCIPLINE_COLORS = ['#ec4899', '#14b8a6', '#84cc16', '#a78bfa', '#f472b6'];

/**
 * Üst üste açılan disiplin (REQ-M05-24): projenin DXF çizimi olan öteki dosyası. Tek renkte, ayarlanabilir
 * saydamlıkla çizilir; büyük çizimlerde görünür alan, ana çizim gibi parça parça yüklenir.
 */
export interface Overlay {
  file: ProjectFile;
  data: DxfData | null;
  color: string;
  /** Opaklık, 0,1–1. */
  opacity: number;
  visible: boolean;
  loading: boolean;
  error?: string;
  /** Açık projeyle koordinat ya da birim uyuşmazlığı (seçili dilde). */
  warning?: () => string;
}

/** Disiplinin okunur adı (belge türü koduna göre; tanınmayan kod olduğu gibi). */
export const disciplineLabel = (f: ProjectFile, names: Map<string, string>) =>
  names.get(f.discipline) ?? f.discipline;
