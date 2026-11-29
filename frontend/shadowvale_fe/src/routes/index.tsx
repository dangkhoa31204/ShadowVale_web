import { Suspense } from 'react';
import { createBrowserRouter, RouterProvider } from 'react-router-dom';
import { commonRoutes } from './commonRoutes';
import { adminRoutes } from './adminRoutes';
const router = createBrowserRouter([adminRoutes, commonRoutes]);
// Khai bao cac trang va route cha.
export function AppRoutes() {
  return <Suspense fallback={<div className="portal-state" role="status">Loading workspace…</div>}><RouterProvider router={router} /></Suspense>;
}
