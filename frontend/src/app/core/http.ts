import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';

/**
 * Veri değiştiren API isteklerine (GET dışı) "X-Dxf-Viewer" başlığı eklenir. Sunucu başlıksız istekleri reddeder: başka bir
 * sitenin sayfası kullanıcının tarayıcısından yerel uygulamaya istek gönderemez (özel başlık ön denetim gerektirir).
 */
export const localRequestInterceptor: HttpInterceptorFn = (req, next) =>
  next(
    req.method !== 'GET' && req.url.startsWith('/api')
      ? req.clone({ setHeaders: { 'X-Dxf-Viewer': '1' } })
      : req,
  );

/** API hata yanıtından kullanıcıya gösterilecek mesajı çıkarır. */
export function errorMessage(e: unknown): string {
  if (e instanceof HttpErrorResponse) {
    if (e.status === 0) return 'Sunucuya ulaşılamıyor. Uygulama kapanmış olabilir.';
    if (e.status === 413) return 'Dosya çok büyük.';
    const body = e.error as {
      message?: string;
      title?: string;
      errors?: Record<string, string[]>;
    } | null;
    if (body?.message) return body.message;
    if (body?.errors) return Object.values(body.errors).flat().join(' ');
    if (body?.title) return body.title;
    return `İstek başarısız (HTTP ${e.status}).`;
  }
  return e instanceof Error ? e.message : 'Beklenmeyen bir hata oluştu.';
}
