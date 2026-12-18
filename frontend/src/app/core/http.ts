import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { lang, t } from './i18n';

/**
 * API isteklerine seçili arayüz dili (Accept-Language) eklenir: sunucunun hata ve uyarı iletileri o dilde döner. Veri
 * değiştiren isteklere (GET dışı) ayrıca "X-Dxf-Viewer" başlığı eklenir. Sunucu bu başlığı taşımayan istekleri reddeder:
 * başka bir sitenin sayfası kullanıcının tarayıcısından yerel uygulamaya istek gönderemez (özel başlık ön denetim
 * gerektirir).
 */
export const localRequestInterceptor: HttpInterceptorFn = (req, next) =>
  next(
    req.url.startsWith('/api')
      ? req.clone({
          setHeaders:
            req.method !== 'GET'
              ? { 'Accept-Language': lang(), 'X-Dxf-Viewer': '1' }
              : { 'Accept-Language': lang() },
        })
      : req,
  );

/** API hata yanıtından kullanıcıya gösterilecek mesajı çıkarır. */
export function errorMessage(e: unknown): string {
  if (e instanceof HttpErrorResponse) {
    if (e.status === 0) return t('errorUnreachable');
    if (e.status === 413) return t('errorTooLarge');
    const body = e.error as {
      message?: string;
      title?: string;
      errors?: Record<string, string[]>;
    } | null;
    if (body?.message) return body.message;
    if (body?.errors) return Object.values(body.errors).flat().join(' ');
    if (body?.title) return body.title;
    return t('errorHttp', { status: e.status });
  }
  return e instanceof Error ? e.message : t('errorUnexpected');
}
