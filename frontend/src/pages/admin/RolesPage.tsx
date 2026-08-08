import { Link } from 'react-router-dom'
import { rolesApi } from '@/api/admin'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'
import { Badge, ErrorState, LoadingState, PageHeader } from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

export function RolesPage() {
  const { hasPermission } = useAuth()
  const roles = useResource(() => rolesApi.list(), [])

  return (
    <div className="stack">
      <PageHeader
        title="Roles and permissions"
        subtitle="A role is a named set of permissions. Endpoints check permissions, never role names, so any role can be re-permissioned."
        actions={
          hasPermission(Permissions.roles.manage) && (
            <Link className="button button--primary" to="/admin/roles/new">
              New role
            </Link>
          )
        }
      />

      <section className="card card--flush">
        {roles.loading && !roles.data ? (
          <LoadingState />
        ) : roles.error ? (
          <div className="card__body">
            <ErrorState error={roles.error} />
          </div>
        ) : (
          <div className="table-wrap">
            <table className="table">
              <thead>
                <tr>
                  <th scope="col">Role</th>
                  <th scope="col">Users</th>
                  <th scope="col">Permissions</th>
                </tr>
              </thead>
              <tbody>
                {roles.data?.map((role) => (
                  <tr key={role.id}>
                    <td>
                      <Link to={`/admin/roles/${role.id}`}>{role.name}</Link> {role.isSystemRole && <Badge tone="info">Built in</Badge>}
                      {role.description && <div className="muted small">{role.description}</div>}
                    </td>
                    <td>{role.userCount}</td>
                    <td>{role.permissionCount}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </div>
  )
}
