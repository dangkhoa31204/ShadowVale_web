import type { Role } from '../../types/user';
export const permissions = {
  author: ['designer'], review: ['admin'], publish: ['admin'],
  analytics: ['designer', 'analyst', 'admin'], exportAnalytics: ['analyst', 'admin'], solverEdit: ['designer'], users: ['admin'],
  versions: ['designer', 'admin'],
} as const satisfies Record<string, readonly Role[]>;
export type Permission = keyof typeof permissions;
// Kiem tra vai tro co quyen yeu cau.
export const can = (role: Role, permission: Permission) =>
  (permissions[permission] as readonly Role[]).includes(role);
// Chon trang mac dinh theo vai tro.
export const homeForRole = (role: Role) => role === 'analyst' ? '/admin/analytics' : role === 'admin' ? '/admin/reviews' : '/admin/content';
// Kiem tra URL dieu huong noi bo an toan.
export const safeRedirect = (value: string | null, role: Role) => {
  const pathname = value?.split(/[?#]/, 1)[0];
  const routes = [...navigationForRole(role), { path: '/admin/change-password' }, ...(can(role, 'versions') ? [{ path: '/admin/releases' }] : []), ...(can(role, 'author') ? [{ path: '/admin/game-catalog' }] : []), ...(can(role, 'analytics') ? [{ path: '/admin/analytics' }] : [])];
  return value && !value.includes('\\') && routes.some(n => pathname === n.path || pathname?.startsWith(n.path + '/')) ? value : homeForRole(role);
};
export const navigation: { label: string; path: string; icon: string; permission?: Permission; group: string }[] = [
  { label: 'Content authoring', path: '/admin/content', icon: 'edit_note', permission: 'author', group: 'Workspace' },
  { label: 'Review content', path: '/admin/reviews', icon: 'fact_check', permission: 'review', group: 'Workspace' },
  { label: 'Versions', path: '/admin/releases', icon: 'deployed_code', permission: 'versions', group: 'Workspace' },
  { label: 'Users', path: '/admin/users', icon: 'group', permission: 'users', group: 'Workspace' },
  { label: 'Analytics', path: '/admin/analytics', icon: 'monitoring', permission: 'analytics', group: 'Insights' },
];
// Lay menu duoc phep theo vai tro.
export const navigationForRole = (role: Role) => navigation
  .filter(n => !n.permission || can(role, n.permission))
  .filter(n => !(role === 'designer' && n.path === '/admin/releases'))
  .map(n => ({ ...n, label: n.path === '/admin/releases' && role === 'admin' ? 'Publish content' : n.label }));
