import { Routes } from '@angular/router';
import { PageTitle } from './core/title';
import { Shell } from './shell/shell';

export const routes: Routes = [
  {
    path: '',
    component: Shell,
    children: [
      {
        path: '',
        title: 'titleProjects' satisfies PageTitle,
        loadComponent: () => import('./pages/projects').then((m) => m.Projects),
      },
      {
        path: 'projects/:id',
        title: 'titleProject' satisfies PageTitle,
        loadComponent: () => import('./pages/project').then((m) => m.ProjectPage),
      },
      {
        path: 'projects/:id/view/:fileId',
        title: 'titleSheet' satisfies PageTitle,
        loadComponent: () => import('./pages/viewer/viewer').then((m) => m.Viewer),
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
