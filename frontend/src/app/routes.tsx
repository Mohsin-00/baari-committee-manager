import type { ComponentType } from 'react';
import { createBrowserRouter } from 'react-router';
import { Broken, Missing } from '../pages/Missing';
import { SignedIn } from './session';
import { Shell } from './Shell';

/** Each page is its own download, so opening an invite link doesn't fetch the whole app. */
const page = <K extends string>(load: () => Promise<Record<K, ComponentType>>, name: K) => async () => ({ Component: (await load())[name] });

const committeePages = [
  { index: true, lazy: page(() => import('../pages/committee/RoundPage'), 'RoundPage') },
  { path: 'register', lazy: page(() => import('../pages/committee/RegisterPage'), 'RegisterPage') },
  { path: 'turns', lazy: page(() => import('../pages/committee/TurnsPage'), 'TurnsPage') },
  { path: 'record', lazy: page(() => import('../pages/committee/RecordPage'), 'RecordPage') },
  { path: 'people', lazy: page(() => import('../pages/committee/PeoplePage'), 'PeoplePage') },
];

export const router = createBrowserRouter([
  {
    Component: Shell,
    ErrorBoundary: Broken,
    HydrateFallback: () => null,
    children: [
      { index: true, lazy: page(() => import('../pages/Home'), 'Home') },
      { path: 'sign-in', lazy: page(() => import('../pages/account/SignIn'), 'SignIn') },
      { path: 'sign-up', lazy: page(() => import('../pages/account/SignUp'), 'SignUp') },
      { path: 'forgot-password', lazy: page(() => import('../pages/account/ForgotPassword'), 'ForgotPassword') },
      { path: 'reset-password', lazy: page(() => import('../pages/account/ResetPassword'), 'ResetPassword') },
      { path: 'join/:code', lazy: page(() => import('../pages/Join'), 'Join') },
      { path: 's/:token', lazy: page(() => import('../pages/committee/CommitteeLayout'), 'SharedCommittee'), children: committeePages },
      {
        Component: SignedIn,
        children: [
          { path: 'new', lazy: page(() => import('../pages/NewCommittee'), 'NewCommittee') },
          { path: 'notifications', lazy: page(() => import('../pages/Notifications'), 'Notifications') },
          { path: 'settings', lazy: page(() => import('../pages/Settings'), 'Settings') },
          { path: 'committees/:id/draw/:drawId', lazy: page(() => import('../pages/draw/DrawRoom'), 'DrawRoom') },
          { path: 'committees/:id', lazy: page(() => import('../pages/committee/CommitteeLayout'), 'MyCommittee'), children: committeePages },
        ],
      },
      { path: '*', Component: Missing },
    ],
  },
]);
