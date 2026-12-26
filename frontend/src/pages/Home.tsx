import { lazy } from 'react';
import { useSession } from '../app/session';

const Dashboard = lazy(() => import('./Dashboard').then((module) => ({ default: module.Dashboard })));
const Landing = lazy(() => import('./Landing').then((module) => ({ default: module.Landing })));

export function Home() {
  return useSession() ? <Dashboard /> : <Landing />;
}
