import { Routes } from '@angular/router';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'studies' },
  {
    path: 'studies',
    loadComponent: () => import('./pages/studies/studies.component').then((m) => m.StudiesComponent)
  },
  {
    path: 'studies/:studyInstanceUid',
    loadComponent: () =>
      import('./pages/study-detail/study-detail.component').then((m) => m.StudyDetailComponent)
  },
  {
    path: 'viewer/:studyInstanceUid/:seriesInstanceUid',
    loadComponent: () => import('./pages/viewer/viewer.component').then((m) => m.ViewerPageComponent)
  },
  {
    path: 'upload',
    loadComponent: () => import('./pages/upload/upload.component').then((m) => m.UploadComponent)
  },
  { path: '**', redirectTo: 'studies' }
];
