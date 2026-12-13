import { Routes } from '@angular/router';
import { documentsGuard, signedInGuard, signedOutGuard, usersGuard } from './core/auth.guards';

export const routes: Routes = [
  {
    path: 'login',
    canActivate: [signedOutGuard],
    loadComponent: () => import('./pages/login/login').then((m) => m.Login),
    title: 'Sign in · InWiki',
  },
  {
    // Opened from an invitation or password reset email. Works signed in or not.
    path: 'set-password',
    loadComponent: () => import('./pages/set-password/set-password').then((m) => m.SetPassword),
    title: 'Choose a password · InWiki',
  },
  {
    path: '',
    canActivate: [signedInGuard],
    loadComponent: () => import('./pages/ask/ask').then((m) => m.Ask),
    title: 'Ask · InWiki',
  },
  {
    // A saved chat. Only its owner can open it; the API answers "not found" to anyone else.
    path: 'chat/:id',
    canActivate: [signedInGuard],
    loadComponent: () => import('./pages/ask/ask').then((m) => m.Ask),
    title: 'Ask · InWiki',
  },
  {
    // Editors and admins manage documents. Members only ask questions.
    path: 'documents',
    canActivate: [documentsGuard],
    loadComponent: () => import('./pages/documents/documents').then((m) => m.Documents),
    title: 'Documents · InWiki',
  },
  {
    path: 'users',
    canActivate: [usersGuard],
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
