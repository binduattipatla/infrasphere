import { Route, Routes } from 'react-router-dom'
import { AnonymousOnlyRoute, ProtectedRoute } from '@/auth/ProtectedRoute'
import { Permissions } from '@/auth/permissions'
import { AppLayout, AuthLayout } from '@/layout/Layouts'
import { RoleDetailPage } from '@/pages/admin/RoleDetailPage'
import { RolesPage } from '@/pages/admin/RolesPage'
import { SiteDetailPage } from '@/pages/admin/SiteDetailPage'
import { SitesPage } from '@/pages/admin/SitesPage'
import { UserCreatePage } from '@/pages/admin/UserCreatePage'
import { UserDetailPage } from '@/pages/admin/UserDetailPage'
import { UsersPage } from '@/pages/admin/UsersPage'
import { AssetCategoriesPage } from '@/pages/assets/AssetCategoriesPage'
import { AssetDetailPage } from '@/pages/assets/AssetDetailPage'
import { AssetFormPage } from '@/pages/assets/AssetFormPage'
import { AssetsPage } from '@/pages/assets/AssetsPage'
import { MaintenancePlanFormPage, MaintenancePlansPage } from '@/pages/maintenance/MaintenancePlansPage'
import { WorkOrderDetailPage } from '@/pages/maintenance/WorkOrderDetailPage'
import { WorkOrderFormPage } from '@/pages/maintenance/WorkOrderFormPage'
import { WorkOrdersPage } from '@/pages/maintenance/WorkOrdersPage'
import { VendorDetailPage } from '@/pages/vendors/VendorDetailPage'
import { HelpdeskSettingsPage } from '@/pages/helpdesk/HelpdeskSettingsPage'
import { AuditTrailPage, CompliancePage, ObligationPage } from '@/pages/compliance/CompliancePages'
import { SpacePage } from '@/pages/space/SpacePage'
import { RequestDetailPage } from '@/pages/helpdesk/RequestDetailPage'
import { NewRequestPage, RequestsPage } from '@/pages/helpdesk/RequestsPage'
import { VendorsPage } from '@/pages/vendors/VendorsPage'
import { ForgotPasswordPage } from '@/pages/ForgotPasswordPage'
import { LoginPage } from '@/pages/LoginPage'
import { OverviewPage } from '@/pages/OverviewPage'
import { NotFoundPage } from '@/pages/PlaceholderPage'
import { RegisterPage } from '@/pages/RegisterPage'
import { ResetPasswordPage } from '@/pages/ResetPasswordPage'

/**
 * The route tree.
 *
 * Two branches: anonymous-only pages (a signed-in user is bounced out of them) and
 * protected pages. Module routes name the permission they need, so the gate is declared
 * next to the route rather than checked inside each page — the page cannot forget.
 */
export function App() {
  return (
    <Routes>
      <Route element={<AnonymousOnlyRoute />}>
        <Route element={<AuthLayout />}>
          <Route path="/login" element={<LoginPage />} />
          <Route path="/register" element={<RegisterPage />} />
          <Route path="/forgot-password" element={<ForgotPasswordPage />} />
          <Route path="/reset-password" element={<ResetPasswordPage />} />
        </Route>
      </Route>

      <Route element={<ProtectedRoute />}>
        <Route element={<AppLayout />}>
          <Route index element={<OverviewPage />} />

          <Route element={<ProtectedRoute anyOf={[Permissions.assets.read]} />}>
            <Route path="/assets" element={<AssetsPage />} />
            <Route path="/assets/categories" element={<AssetCategoriesPage />} />
            <Route path="/assets/:id" element={<AssetDetailPage />} />
          </Route>

          <Route element={<ProtectedRoute anyOf={[Permissions.assets.create]} />}>
            <Route path="/assets/new" element={<AssetFormPage />} />
          </Route>

          <Route element={<ProtectedRoute anyOf={[Permissions.assets.update]} />}>
            <Route path="/assets/:id/edit" element={<AssetFormPage />} />
          </Route>

          <Route element={<ProtectedRoute anyOf={[Permissions.maintenance.read]} />}>
            <Route path="/maintenance" element={<WorkOrdersPage />} />
            <Route path="/maintenance/work-orders/:id" element={<WorkOrderDetailPage />} />
            <Route path="/maintenance/plans" element={<MaintenancePlansPage />} />
            <Route path="/maintenance/plans/:id" element={<MaintenancePlanFormPage />} />
          </Route>

          <Route element={<ProtectedRoute anyOf={[Permissions.maintenance.create]} />}>
            <Route path="/maintenance/new" element={<WorkOrderFormPage />} />
            <Route path="/maintenance/work-orders/:id/edit" element={<WorkOrderFormPage />} />
          </Route>

          <Route element={<ProtectedRoute anyOf={[Permissions.maintenance.managePpm]} />}>
            <Route path="/maintenance/plans/new" element={<MaintenancePlanFormPage />} />
          </Route>

          <Route element={<ProtectedRoute anyOf={[Permissions.vendors.read]} />}>
            <Route path="/vendors" element={<VendorsPage />} />
            <Route path="/vendors/:id" element={<VendorDetailPage />} />
          </Route>

          <Route element={<ProtectedRoute anyOf={[Permissions.helpdesk.read]} />}>
            <Route path="/helpdesk" element={<RequestsPage />} />
            <Route path="/helpdesk/requests/:id" element={<RequestDetailPage />} />
          </Route>

          <Route element={<ProtectedRoute anyOf={[Permissions.helpdesk.create]} />}>
            <Route path="/helpdesk/new" element={<NewRequestPage />} />
          </Route>

          <Route element={<ProtectedRoute anyOf={[Permissions.helpdesk.manageSla]} />}>
            <Route path="/helpdesk/settings" element={<HelpdeskSettingsPage />} />
          </Route>

          <Route element={<ProtectedRoute anyOf={[Permissions.compliance.read]} />}>
            <Route path="/compliance" element={<CompliancePage />} />
            <Route path="/compliance/obligations/:id" element={<ObligationPage />} />
          </Route>

          <Route element={<ProtectedRoute anyOf={[Permissions.compliance.manage]} />}>
            <Route path="/compliance/new" element={<ObligationPage />} />
          </Route>

          <Route element={<ProtectedRoute anyOf={[Permissions.audit.read]} />}>
            <Route path="/compliance/audit-trail" element={<AuditTrailPage />} />
          </Route>

          <Route element={<ProtectedRoute anyOf={[Permissions.space.read]} />}>
            <Route path="/space" element={<SpacePage />} />
          </Route>

          <Route element={<ProtectedRoute anyOf={[Permissions.users.read]} />}>
            <Route path="/admin/users" element={<UsersPage />} />
            <Route path="/admin/users/:id" element={<UserDetailPage />} />
          </Route>

          <Route element={<ProtectedRoute anyOf={[Permissions.users.create]} />}>
            <Route path="/admin/users/new" element={<UserCreatePage />} />
          </Route>

          <Route element={<ProtectedRoute anyOf={[Permissions.sites.read]} />}>
            <Route path="/admin/sites" element={<SitesPage />} />
            <Route path="/admin/sites/:id" element={<SiteDetailPage />} />
          </Route>

          <Route element={<ProtectedRoute anyOf={[Permissions.roles.read]} />}>
            <Route path="/admin/roles" element={<RolesPage />} />
            <Route path="/admin/roles/:id" element={<RoleDetailPage />} />
          </Route>

          <Route element={<ProtectedRoute anyOf={[Permissions.roles.manage]} />}>
            <Route path="/admin/roles/new" element={<RoleDetailPage />} />
          </Route>
        </Route>
      </Route>

      <Route path="*" element={<NotFoundPage />} />
    </Routes>
  )
}
