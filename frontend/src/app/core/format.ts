import { computed, Pipe, PipeTransform } from '@angular/core';
import { locale } from './i18n';

/** Seçili dilin biçimlendiricileri; dil değişince yeniden oluşturulur. */
const formats = computed(() => ({
  date: new Intl.DateTimeFormat(locale(), { day: '2-digit', month: '2-digit', year: 'numeric' }),
  dateTime: new Intl.DateTimeFormat(locale(), {
    day: '2-digit',
    month: '2-digit',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  }),
  number: new Intl.NumberFormat(locale(), { maximumFractionDigits: 2 }),
}));

// Pipe'lar saf değildir (pure: false): girdi aynı kalsa da dil değişince yeniden biçimlendirirler. Biçimlendiriciler
// önbellekte olduğundan her çizimde yeniden oluşturulmaz.

@Pipe({ name: 'localDate', pure: false })
export class LocalDatePipe implements PipeTransform {
  transform(v: string | null | undefined, withTime = false): string {
    if (!v) return '—';
    const t = new Date(v);
    if (isNaN(t.getTime())) return '—';
    const f = formats();
    return (withTime ? f.dateTime : f.date).format(t);
  }
}

@Pipe({ name: 'localNumber', pure: false })
export class LocalNumberPipe implements PipeTransform {
  transform(v: number | null | undefined, extra = ''): string {
    return v === null || v === undefined
      ? '—'
      : formats().number.format(v) + (extra ? ' ' + extra : '');
  }
}

@Pipe({ name: 'fileSize', pure: false })
export class FileSizePipe implements PipeTransform {
  transform(v: number): string {
    const n = formats().number;
    if (v < 1024) return `${v} B`;
    if (v < 1024 * 1024) return `${n.format(v / 1024)} KB`;
    return `${n.format(v / 1024 / 1024)} MB`;
  }
}

/**
 * Revizyon eki: ayraçtan (boşluk, tire, alt çizgi ya da parantez) sonra R1, R2… ya da Rev, Revize, Revizyon (ardından
 * isteğe bağlı numara). Sunucudaki FileService.RevisionSuffix ile aynıdır.
 */
const REVISION_SUFFIX =
  /(?:[\s_-]+\(?|\s*\()(?:R\d+|REV(?:[İIı]ZE|[İIı]ZYON)?(?:[\s._-]*\d+)?)\)?$/i;

/**
 * Aynı paftanın sürümlerini eşleştiren anahtar: uzantısız, revizyon ekleri atılmış, büyük harfli dosya adı. Sunucudaki
 * FileService.SheetKey ile aynıdır: "MIM-01.pdf", "MIM-01-R2.pdf" ve "MIM-01-Revize.pdf" aynı paftanın sürümleridir.
 */
export function sheetKey(fileName: string): string {
  let name = fileName.replace(/\.[^.]+$/, '').trim();
  for (let i = 0; i < 3; i++) {
    const m = REVISION_SUFFIX.exec(name);
    if (!m || m.index === 0) break;
    name = name.slice(0, m.index).trimEnd();
  }
  // Sunucu ToUpperInvariant kullanır: Türkçe "i" de "I" olur.
  return name.replace(/i/g, 'I').toUpperCase();
}
