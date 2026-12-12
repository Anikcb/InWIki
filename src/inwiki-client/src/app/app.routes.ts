import { Routes } from '@angular/router';

export const routes: Routes = [
  { path: '', loadComponent: () => import('./pages/ask/ask').then((m) => m.Ask), title: 'Ask · InWiki' },
  {
    path: 'documents',
    loadComponent: () => import('./pages/documents/documents').then((m) => m.Documents),
    title: 'Documents · InWiki',
  },
  { path: '**', redirectTo: '' },
];
