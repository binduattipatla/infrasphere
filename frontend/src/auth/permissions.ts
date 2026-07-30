/**
 * Permission names, mirroring `InfraSphere.Domain/Constants/Permissions.cs`.
 *
 * These decide what the interface offers. They do not decide what is allowed — the API
 * checks the same names server-side on every request, so a user who edits their token or
 * calls an endpoint directly gains nothing. Hiding a button the API would refuse anyway
 * is a courtesy, not a control.
 */
export const Permissions = {
  platform: {
    globalScope: 'platform.global_scope',
  },
  users: {
    read: 'users.read',
    create: 'users.create',
    update: 'users.update',
    deactivate: 'users.deactivate',
    assignRoles: 'users.assign_roles',
  },
  roles: {
    read: 'roles.read',
    manage: 'roles.manage',
    managePermissions: 'roles.manage_permissions',
  },
  sites: {
    read: 'sites.read',
    manage: 'sites.manage',
  },
  audit: {
    read: 'audit.read',
  },
  assets: {
    read: 'assets.read',
    create: 'assets.create',
    update: 'assets.update',
    retire: 'assets.retire',
    transfer: 'assets.transfer',
    manageCategories: 'assets.manage_categories',
  },
  maintenance: {
    read: 'maintenance.read',
    create: 'maintenance.create',
    assign: 'maintenance.assign',
    complete: 'maintenance.complete',
    approve: 'maintenance.approve',
    managePpm: 'maintenance.manage_ppm',
  },
  vendors: {
    read: 'vendors.read',
    create: 'vendors.create',
    update: 'vendors.update',
    manageContracts: 'vendors.manage_contracts',
    evaluate: 'vendors.evaluate',
  },
  helpdesk: {
    read: 'helpdesk.read',
    create: 'helpdesk.create',
    assign: 'helpdesk.assign',
    resolve: 'helpdesk.resolve',
    manageSla: 'helpdesk.manage_sla',
  },
  compliance: {
    read: 'compliance.read',
    manage: 'compliance.manage',
    attest: 'compliance.attest',
  },
  space: {
    read: 'space.read',
    manage: 'space.manage',
  },
} as const
