import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import {
  provideRouter,
  RouteReuseStrategy,
  TitleStrategy,
  withComponentInputBinding,
} from '@angular/router';
import { routes } from './app.routes';
import { ViewerReuseStrategy } from './core/route-reuse';
import { localRequestInterceptor } from './core/http';
import { LocalizedTitleStrategy } from './core/title';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes, withComponentInputBinding()),
    { provide: RouteReuseStrategy, useClass: ViewerReuseStrategy },
    { provide: TitleStrategy, useClass: LocalizedTitleStrategy },
    provideHttpClient(withInterceptors([localRequestInterceptor])),
  ],
};
