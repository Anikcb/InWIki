import { Routes } from '@angular/router';
import { ownerGuard, signedInGuard, signedOutGuard } from './core/auth.guards';

export const routes: Routes = [
  {
    path: 'login',
    canActivate: [signedOutGuard],
    loadComponent: () => import('./pages/login/login').then((m) => m.Login),
    title: 'Sign in · InWiki',
  },
  {
    path: '',
    canActivate: [signedInGuard],
    loadComponent: () => import('./pages/ask/ask').then((m) => m.Ask),
    title: 'Ask · InWiki',
  },
  {
    // Only CEO, CTO and HR manage documents. Employees only ask questions.
    path: 'documents',
    canActivate: [ownerGuard],
    loadComponent: () => import('./pages/documents/documents').then((m) => m.Documents),
    title: 'Documents · InWiki',
  },
  {
    path: 'users',
    canActivate: [ownerGuard],
    loadComponent: () => import('./pages/users/users').then((m) => m.Users),
    title: 'Users · InWiki',
  },
  {
    path: 'account',
    canActivate: [signedInGuard],
    loadComponent: () => import('./pages/account/account').then((m) => m.Account),
    title: 'Your account · InWiki',
  },
  { path: '**', redirectTo: '' },
];
