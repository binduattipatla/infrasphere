import { NavLink, Outlet, useNavigate } from 'react-router-dom'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'

/** The centred shell the sign-in, registration and password pages sit in. */
export function AuthLayout() {
  return (
    <div className="auth-layout">
      <div className="auth-layout__panel">
        <header className="auth-layout__brand">
          <span className="brand-mark" aria-hidden="true">
            IS
          </span>
          <div>
            <p className="brand-name">InfraSphere</p>
            <p className="brand-tagline">Integrated Facilities Management</p>
          </div>
        </header>

        <main>
          <Outlet />
        </main>

        <footer className="auth-layout__footer">
          <p className="muted small">Identity, access control and the asset register</p>
        </footer>
      </div>
    </div>
  )
}

/**
 * Navigation for a signed-in user.
 *
 * Each entry names the permission it needs and is hidden when the user does not hold it.
 * Hiding a link the API would refuse anyway keeps the interface honest about what this
 * person can actually do; it is not what enforces the rule.
 */
const NAV_ITEMS: Array<{ to: string; label: string; permission?: string }> = [
  { to: '/', label: 'Overview' },
  { to: '/assets', label: 'Assets', permission: Permissions.assets.read },
  { to: '/maintenance', label: 'Maintenance', permission: Permissions.maintenance.read },
  { to: '/vendors', label: 'Vendors', permission: Permissions.vendors.read },
  { to: '/helpdesk', label: 'Helpdesk', permission: Permissions.helpdesk.read },
  { to: '/compliance', label: 'Compliance', permission: Permissions.compliance.read },
  { to: '/space', label: 'Space', permission: Permissions.space.read },
  { to: '/admin/sites', label: 'Sites', permission: Permissions.sites.read },
  { to: '/admin/users', label: 'Users', permission: Permissions.users.read },
  { to: '/admin/roles', label: 'Roles', permission: Permissions.roles.read },
]

export function AppLayout() {
  const { user, logout, hasPermission } = useAuth()
  const navigate = useNavigate()

  async function handleSignOut() {
    await logout()
    navigate('/login', { replace: true })
  }

  const visibleItems = NAV_ITEMS.filter((item) => !item.permission || hasPermission(item.permission))

  return (
    <div className="app-layout">
      <header className="app-header">
        <div className="app-header__brand">
          <span className="brand-mark" aria-hidden="true">
            IS
          </span>
          <span className="brand-name">InfraSphere</span>
        </div>

        <nav className="app-nav" aria-label="Main">
          {visibleItems.map((item) => (
            <NavLink
              key={item.to}
              to={item.to}
              end={item.to === '/'}
              className={({ isActive }) => (isActive ? 'app-nav__link app-nav__link--active' : 'app-nav__link')}
            >
              {item.label}
            </NavLink>
          ))}
        </nav>

        <div className="app-header__user">
          <div className="app-header__identity">
            <span className="app-header__name">{user?.fullName}</span>
            <span className="muted small">{user?.roles.join(', ') || 'No roles assigned'}</span>
          </div>
          <button type="button" className="button button--ghost" onClick={() => void handleSignOut()}>
            Sign out
          </button>
        </div>
      </header>

      <main className="app-main">
        <Outlet />
      </main>
    </div>
  )
}
