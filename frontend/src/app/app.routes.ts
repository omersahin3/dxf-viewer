import { Routes } from '@angular/router';
import { Shell } from './shell/shell';

export const routes: Routes = [
  {
    path: '',
    component: Shell,
    children: [
      {
        path: '',
        title: 'Projeler · DXF Görüntüleyici',
        loadComponent: () => import('./pages/projects').then((m) => m.Projects),
      },
      {
        path: 'projects/:id',
        title: 'Proje · DXF Görüntüleyici',
        loadComponent: () => import('./pages/project').then((m) => m.ProjectPage),
      },
      {
        path: 'projects/:id/view/:fileId',
        title: 'Pafta · DXF Görüntüleyici',
        loadComponent: () => import('./pages/viewer/viewer').then((m) => m.Viewer),
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
