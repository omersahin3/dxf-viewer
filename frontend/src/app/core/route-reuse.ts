import { ActivatedRouteSnapshot, BaseRouteReuseStrategy } from '@angular/router';

/**
 * Görüntüleyicide başka bir dosyaya (ör. sürüm seçiciyle önceki sürüme) geçilince bileşen yeniden kurulur: çizim,
 * karşılaştırma, disiplinler ve işaretlemeler yeni dosyayla temiz başlar. Öteki sayfalarda varsayılan davranış sürer.
 */
export class ViewerReuseStrategy extends BaseRouteReuseStrategy {
  override shouldReuseRoute(
    future: ActivatedRouteSnapshot,
    current: ActivatedRouteSnapshot,
  ): boolean {
    if (future.routeConfig !== current.routeConfig) return false;
    return (
      future.routeConfig?.path !== 'projects/:id/view/:fileId' ||
      future.params['fileId'] === current.params['fileId']
    );
  }
}
