import type { RouteObject } from 'react-router-dom';
import { Navigate } from 'react-router-dom';
import { InternalLayout } from '../layouts/InternalLayout';
import { ProtectedRoute } from './guards/ProtectedRoute';
import { permissions, type Permission } from '../features/auth/access';
import { HomeRedirect } from '../features/auth/RoleHome';
import { Content, Reviews, Releases, Analytics, Users, ChangePassword } from './routePages';
// Gioi han route theo quyen cua vai tro.
function guard(permission: Permission, element: React.ReactNode) {
  return <ProtectedRoute allowedRoles={permissions[permission]}>{element}</ProtectedRoute>;
}
export const adminRoutes: RouteObject = {
  path: '/admin',
  element: <ProtectedRoute><InternalLayout /></ProtectedRoute>,
  children: [
    { index: true, element: <HomeRedirect /> },
    { path: 'content', element: guard('author', <Content />) },
    { path: 'content/:draftId', element: guard('author', <Content />) },
    { path: 'reviews', element: guard('review', <Reviews />) },
    { path: 'releases', element: guard('versions', <Releases />) },
    { path: 'users', element: guard('users', <Users />) },
    { path: 'change-password', element: <ChangePassword /> },
    { path: 'analytics', element: guard('analytics', <Analytics />) },
    { path: 'game-catalog', element: guard('author', <Navigate to="/admin/content?view=unity" replace />) },
  ],
};
