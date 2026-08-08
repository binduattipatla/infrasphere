import { sitesApi } from '@/api/assets'
import type { ApiError } from '@/api/errors'
import type { UserProfileFields } from '@/api/types'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'
import { Field } from '@/components/Form'
import { CheckboxField, SelectField, blankToNull } from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

export interface ProfileFormState {
  firstName: string
  lastName: string
  phoneNumber: string
  jobTitle: string
  employeeNumber: string
  primarySiteId: string
  siteIds: string[]
}

export const EMPTY_PROFILE: ProfileFormState = {
  firstName: '',
  lastName: '',
  phoneNumber: '',
  jobTitle: '',
  employeeNumber: '',
  primarySiteId: '',
  siteIds: [],
}

export function toProfileFields(form: ProfileFormState): UserProfileFields {
  return {
    firstName: form.firstName.trim(),
    lastName: form.lastName.trim(),
    phoneNumber: blankToNull(form.phoneNumber),
    jobTitle: blankToNull(form.jobTitle),
    employeeNumber: blankToNull(form.employeeNumber),
    primarySiteId: form.primarySiteId || null,
    siteIds: form.siteIds,
  }
}

/**
 * Name, contact details and site scope — shared by the create and edit forms.
 *
 * The site list needs `sites.read`. Without it the scope cannot be edited from here,
 * and the form says so rather than showing an empty list that looks like "no sites".
 */
export function UserProfileInputs({
  form,
  setForm,
  error,
}: {
  form: ProfileFormState
  setForm: (form: ProfileFormState) => void
  error: ApiError | null
}) {
  const { hasPermission } = useAuth()
  const canReadSites = hasPermission(Permissions.sites.read)
  const sites = useResource(() => (canReadSites ? sitesApi.list() : Promise.resolve([])), [canReadSites])

  const bind = (field: Exclude<keyof ProfileFormState, 'siteIds'>) => ({
    value: form[field],
    onChange: (e: { target: { value: string } }) => setForm({ ...form, [field]: e.target.value }),
    error: error?.fieldError(field),
  })

  function toggleSite(siteId: string, checked: boolean) {
    setForm({ ...form, siteIds: checked ? [...form.siteIds, siteId] : form.siteIds.filter((id) => id !== siteId) })
  }

  return (
    <>
      <div className="form-grid">
        <Field label="First name *" maxLength={100} {...bind('firstName')} />
        <Field label="Last name *" maxLength={100} {...bind('lastName')} />
        <Field label="Job title" maxLength={150} {...bind('jobTitle')} />
        <Field label="Phone" type="tel" maxLength={32} {...bind('phoneNumber')} />
        <Field label="Employee number" maxLength={64} {...bind('employeeNumber')} />
        {canReadSites && (
          <SelectField label="Primary site" {...bind('primarySiteId')}>
            <option value="">None</option>
            {sites.data?.map((s) => (
              <option key={s.id} value={s.id}>
                {s.code} — {s.name}
              </option>
            ))}
          </SelectField>
        )}
      </div>

      {canReadSites ? (
        <fieldset className="fieldset">
          <legend className="field__label">Additional sites</legend>
          <p className="field__hint">
            The primary site is always included. Users holding <code>platform.global_scope</code> see every site regardless.
          </p>
          <div className="checkbox-grid">
            {sites.data
              ?.filter((s) => s.id !== form.primarySiteId)
              .map((s) => (
                <CheckboxField
                  key={s.id}
                  label={`${s.code} — ${s.name}`}
                  checked={form.siteIds.includes(s.id)}
                  onChange={(checked) => toggleSite(s.id, checked)}
                />
              ))}
          </div>
        </fieldset>
      ) : (
        <p className="muted small">Site scope can be changed by someone who can view sites.</p>
      )}
    </>
  )
}
