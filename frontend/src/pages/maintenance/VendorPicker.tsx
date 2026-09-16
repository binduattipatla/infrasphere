import { vendorsApi } from '@/api/vendors'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'
import { SelectField } from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

/**
 * Chooses a contractor to assign work to. Lists only vendors that may take work today —
 * active, with insurance in date — which is the same rule the API applies on assignment.
 */
export function VendorPicker({ value, onChange, error }: { value: string; onChange: (vendorId: string) => void; error?: string | undefined }) {
  const { hasPermission } = useAuth()
  const canAssign = hasPermission(Permissions.maintenance.assign)
  const vendors = useResource(() => (canAssign ? vendorsApi.assignable() : Promise.resolve([])), [canAssign])

  if (!canAssign) return null

  return (
    <SelectField
      label="Vendor"
      value={value}
      onChange={(e) => onChange(e.target.value)}
      error={error}
      hint="Only active vendors with insurance in date are offered."
    >
      <option value="">No vendor</option>
      {vendors.data?.map((v) => (
        <option key={v.id} value={v.id}>
          {v.name}
          {v.trade ? ` — ${v.trade}` : ''}
        </option>
      ))}
    </SelectField>
  )
}
