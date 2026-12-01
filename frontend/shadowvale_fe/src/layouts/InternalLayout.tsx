import { useRef, useState } from 'react';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { AccountMenu } from '../features/auth/AccountMenu';
import { Link, NavLink, Outlet, useLocation } from 'react-router-dom';
import { useAuth } from '../hooks/useAuth';
import { navigationForRole } from '../features/auth/access';
import { isDemoMode } from '../config/environment';
import { WorkspaceProvider } from '../features/content/WorkspaceProvider';
import { useWorkspace } from '../features/content/workspaceContext';
import { ThemeToggle } from '../features/shared/ThemeToggle';
import { Icon } from '../features/shared/ui';
const roleName = { admin: 'Admin', designer: 'Designer', analyst: 'Analyst' } as const;
// Hien menu, dau trang va khu vuc noi dung.
function Shell() {
  const { user } = useAuth();
  const { state } = useWorkspace();
  const { pathname } = useLocation();
  const [open, setOpen] = useState(false);
  const menuButton = useRef<HTMLButtonElement>(null);
  const links = user ? navigationForRole(user.role) : [];
  const groups = [...new Set(links.map(link => link.group))];
  const section = links.find(link => pathname === link.path || pathname.startsWith(link.path + '/'))?.label
    ?? (pathname === '/admin/change-password' ? 'Change password' : 'Workspace');
  const inReview = state.drafts.filter(draft => draft.status === 'in_review').length;

  return <div className="portal sv-shell" onKeyDown={event => {
    if (event.key === 'Escape' && open) {
      setOpen(false);
      menuButton.current?.focus();
    }
  }}>
    <a className="sv-skip" href="#workspace-main">Skip to content</a>
    {open && <button className="sv-sidebar-scrim" aria-label="Close navigation" onClick={() => { setOpen(false); menuButton.current?.focus(); }} />}
    <aside id="portal-sidebar" className={'sv-sidebar ' + (open ? 'is-open' : '')}>
      <Link to="/admin" className="sv-brand" onClick={() => setOpen(false)}>
        <span className="sv-brand-mark"><Icon name="map" /></span><span>ShadowVale</span>
      </Link>
      <nav aria-label="Main navigation">
        {groups.map(group => <div className="sv-nav-group" key={group}>
          <span className="sv-nav-heading">{group}</span>
          {links.filter(link => link.group === group).map(link => <NavLink
            key={link.path} to={link.path} onClick={() => setOpen(false)}
            className={({ isActive }) => 'sv-nav-link ' + (isActive ? 'is-active' : '')}>
            <Icon name={link.icon} /><span>{link.label}</span>
            {link.path === '/admin/reviews' && inReview > 0 && <Badge className="ml-auto bg-sidebar-primary text-sidebar-primary-foreground">{inReview}</Badge>}
          </NavLink>)}
        </div>)}
      </nav>
    </aside>
    <div className="sv-shell-body">
      <header className="sv-header">
        <div>
          <Button ref={menuButton} variant="ghost" size="icon" className="min-[761px]:hidden"
            onClick={() => setOpen(!open)} aria-label="Toggle navigation" aria-controls="portal-sidebar" aria-expanded={open}>
            <Icon name="menu" />
          </Button>
          {user && <><span className="sv-header-role">{roleName[user.role]} workspace</span><span className="sv-header-divider text-muted-foreground" aria-hidden="true">/</span></>}
          <span className="sv-header-section">{section}</span>
        </div>
        <div className="sv-header-tools">
          {isDemoMode && <Badge variant="outline" className="font-mono text-warning">DEMO</Badge>}
          <ThemeToggle />
          <AccountMenu />
        </div>
      </header>
      <main id="workspace-main" className="sv-main" tabIndex={-1}><Outlet /></main>
    </div>
  </div>;
}
// Dat cac provider cho man hinh noi bo.
export function InternalLayout() {
  const { user } = useAuth();
  return <WorkspaceProvider key={user?.id}><Shell /></WorkspaceProvider>;
}
