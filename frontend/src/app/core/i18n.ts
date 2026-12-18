import { computed, signal } from '@angular/core';

/** Arayüz dilleri. */
export type Lang = 'tr' | 'en';
export const LANGS: readonly Lang[] = ['tr', 'en'];

/** Metindeki {ad} yer tutucularının değerleri. */
export type TextParams = Record<string, string | number>;

const STORAGE_KEY = 'dxf-viewer.lang';

/** Kayıtlı seçim; yoksa tarayıcının (masaüstü pakette Windows'un) dili: Türkçeyse Türkçe, değilse İngilizce. */
function initialLang(): Lang {
  try {
    const saved = localStorage.getItem(STORAGE_KEY);
    if (saved === 'tr' || saved === 'en') return saved;
  } catch {
    // Depolama kapalıysa (ör. gizli pencere ayarı) tarayıcı dili kullanılır.
  }
  return navigator.language?.toLowerCase().startsWith('tr') ? 'tr' : 'en';
}

/**
 * Seçili arayüz dili. Şablonlar, computed sinyaller ve efektler metinleri t() ile okuduğundan dil değişince kendiliğinden
 * yenilenir.
 */
export const lang = signal<Lang>(initialLang());

/** Tarih ve sayı biçimleri için yerel ayar: İngilizcede gün/ay/yıl ve 24 saat (en-GB). */
export const locale = computed(() => (lang() === 'tr' ? 'tr-TR' : 'en-GB'));

/** Dili değiştirir ve bu bilgisayarda hatırlar. */
export function setLang(value: Lang): void {
  lang.set(value);
  try {
    localStorage.setItem(STORAGE_KEY, value);
  } catch {
    // Kaydedilemese de bu oturumda seçilen dil geçerlidir.
  }
}

/**
 * Bir metin sözlüğü tanımlar: her anahtarın her dilde karşılığı bulunmalıdır, eksik çeviri derleme hatası verir. Dönen
 * işlev seçili dildeki metni verir:
 * - {ad} yer tutucuları parametrelerle doldurulur;
 * - "tekil|çoğul" biçimindeki metinde n parametresi 1 ise ilk, değilse ikinci biçim seçilir (İngilizce çoğullar için;
 *   Türkçede sayıdan sonra isim tekil kaldığından Türkçe metinlerde gerekmez).
 */
export function defineTexts<K extends string>(texts: Record<K, Record<Lang, string>>) {
  return (key: K, params?: TextParams): string => format(texts[key][lang()], params);
}

/** Dile göre tablolarda (ör. DXF türlerinin adları) seçili dildeki karşılık. */
export const pick = (text: Record<Lang, string>): string => text[lang()];

export function format(text: string, params?: TextParams): string {
  if (!params) return text;
  if (text.includes('|') && 'n' in params)
    text = text.split('|')[Number(params['n']) === 1 ? 0 : 1];
  return text.replace(/\{(\w+)\}/g, (m, k: string) => (k in params ? String(params[k]) : m));
}

/** Uygulamanın her yerinde kullanılan metinler. */
export const t = defineTexts({
  appName: { tr: 'DXF Görüntüleyici', en: 'DXF Viewer' },
  appTagline: {
    tr: 'DXF ve PDF paftalarını görüntüleme, karşılaştırma ve not alma',
    en: 'View, compare and mark up DXF and PDF sheets',
  },
  navProjects: { tr: 'Projeler', en: 'Projects' },
  language: { tr: 'Dil', en: 'Language' },
  titleProjects: { tr: 'Projeler', en: 'Projects' },
  titleProject: { tr: 'Proje', en: 'Project' },
  titleSheet: { tr: 'Pafta', en: 'Sheet' },
  loading: { tr: 'Yükleniyor', en: 'Loading' },
  save: { tr: 'Kaydet', en: 'Save' },
  cancel: { tr: 'Vazgeç', en: 'Cancel' },
  close: { tr: 'Kapat', en: 'Close' },
  delete: { tr: 'Sil', en: 'Delete' },
  rename: { tr: 'Yeniden adlandır', en: 'Rename' },
  projectName: { tr: 'Proje adı', en: 'Project name' },
  errorUnreachable: {
    tr: 'Sunucuya ulaşılamıyor. Uygulama kapanmış olabilir.',
    en: 'Cannot reach the server. The app may have been closed.',
  },
  errorTooLarge: { tr: 'Dosya çok büyük.', en: 'The file is too large.' },
  errorHttp: { tr: 'İstek başarısız (HTTP {status}).', en: 'The request failed (HTTP {status}).' },
  errorUnexpected: { tr: 'Beklenmeyen bir hata oluştu.', en: 'An unexpected error occurred.' },
  unit: { tr: 'birim', en: 'units' },
});
