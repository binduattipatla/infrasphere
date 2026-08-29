import { useState } from 'react'
import type { FormEvent, ReactNode } from 'react'
import { Link, useParams } from 'react-router-dom'
import { maintenanceApi } from '@/api/maintenance'
import { ApiError } from '@/api/errors'
import type { WorkOrderAction, WorkOrderDetail, WorkOrderLog } from '@/api/types'
import { useAuth } from '@/auth/useAuth'
import { Permissions } from '@/auth/permissions'
import { PriorityBadge, WorkOrderStatusBadge } from '@/components/AssetBadges'
import { Alert, Field, SubmitButton } from '@/components/Form'
import {
  Badge,
  ErrorState,
  LoadingState,
  PageHeader,
  SelectField,
  TextAreaField,
  formatDate,
  formatDateTime,
  humanize,
  numberOrNull,
} from '@/components/Ui'
import { useResource } from '@/hooks/useResource'
import { VendorPicker } from './VendorPicker'

/** Button label and whether the action needs a reason, for every action the API offers. */
const ACTIONS: Record<WorkOrderAction, { label: string; needsReason: boolean; danger?: boolean; primary?: boolean }> = {
  Approve: { label: 'Approve', needsReason: false, primary: true },
  Reject: { label: 'Reject', needsReason: true, danger: true },
  Assign: { label: 'Assign', needsReason: false },
  Start: { label: 'Start work', needsReason: false, primary: true },
  Hold: { label: 'Put on hold', needsReason: true },
  Resume: { label: 'Resume', needsReason: false, primary: true },
  Complete: { label: 'Complete', needsReason: false, primary: true },
  Verify: { label: 'Verify', needsReason: false, primary: true },
  Reopen: { label: 'Reopen', needsReason: true },
  Close: { label: 'Close', needsReason: false, primary: true },
  Cancel: { label: 'Cancel work order', needsReason: true, danger: true },
}

function formatMinutes(minutes: number): string {
  if (minutes < 60) return `${minutes} min`
  const hours = Math.floor(minutes / 60)
  const rest = minutes % 60
  return rest ? `${hours} h ${rest} min` : `${hours} h`
}

function money(amount: number | undefined, currency: string | undefined): string {
  return amount == null ? '—' : `${amount.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })} ${currency ?? ''}`.trim()
}

export function WorkOrderDetailPage() {
  const { id = '' } = useParams()
  const { hasPermission } = useAuth()
  const workOrder = useResource(() => maintenanceApi.get(id), [id])
  const [pending, setPending] = useState<WorkOrderAction | null>(null)
  const [notice, setNotice] = useState<string | null>(null)

  if (workOrder.loading && !workOrder.data) return <LoadingState label="Loading work order…" />
  if (workOrder.error || !workOrder.data) return <ErrorState error={workOrder.error} title="Could not load this work order" />

  const w = workOrder.data

  function saved(updated: WorkOrderDetail, message?: string) {
    workOrder.setData(updated)
    setPending(null)
    if (message) setNotice(message)
  }

  return (
    <div className="stack">
      <p className="small">
        <Link to="/maintenance">← Work orders</Link>
      </p>

      <PageHeader
        title={
          <>
            <span className="mono">{w.reference}</span> · {w.title}
          </>
        }
        subtitle={
          <span className="badge-row">
            <WorkOrderStatusBadge status={w.status} />
            <PriorityBadge priority={w.priority} />
            <Badge>{w.type}</Badge>
            {w.isOverdue && <Badge tone="danger">Overdue</Badge>}
            <span>
              {w.siteCode} — {w.siteName}
              {w.locationPath ? ` · ${w.locationPath}` : ''}
            </span>
          </span>
        }
        actions={
          <>
            {(w.status === 'Draft' || w.status === 'Approved') && hasPermission(Permissions.maintenance.create) && (
              <Link className="button button--ghost" to={`/maintenance/work-orders/${w.id}/edit`}>
                Edit
              </Link>
            )}
            {w.availableActions.map((action) => (
              <button
                key={action}
                type="button"
                className={`button ${ACTIONS[action].danger ? 'button--danger' : ACTIONS[action].primary ? 'button--primary' : 'button--ghost'}`}
                onClick={() => {
                  setNotice(null)
                  setPending(action)
                }}
              >
                {ACTIONS[action].label}
              </button>
            ))}
          </>
        }
      />

      {notice && (
        <Alert tone="success">
          <p>{notice}</p>
        </Alert>
      )}

      {w.requiresApproval && (
        <Alert tone="info" title="Approval needed">
          <p>The estimate is above the approval threshold, so this work order must be approved before anyone is assigned.</p>
        </Alert>
      )}

      {pending === 'Assign' && <AssignPanel workOrder={w} onCancel={() => setPending(null)} onDone={(u) => saved(u, 'Assigned.')} />}
      {pending && pending !== 'Assign' && (
        <ActionPanel workOrder={w} action={pending} onCancel={() => setPending(null)} onDone={(u) => saved(u, `${ACTIONS[pending].label}: done.`)} />
      )}

      <section className="card">
        <dl className="detail-grid">
          <Item label="Asset">
            {w.assetId ? (
              <Link to={`/assets/${w.assetId}`}>
                <span className="mono">{w.assetTag}</span> {w.assetName}
              </Link>
            ) : undefined}
          </Item>
          <Item label="Assigned to">{[w.assignedToName, w.assignedVendorName].filter(Boolean).join(' · ') || undefined}</Item>
          <Item label="Requested by">{w.requestedByName}</Item>
          <Item label="Due">{w.dueAtUtc ? formatDateTime(w.dueAtUtc) : undefined}</Item>
          <Item label="Estimate">{w.estimatedCost != null ? money(w.estimatedCost, w.currencyCode) : undefined}</Item>
          <Item label="Actual cost">{money(w.actualCost, w.currencyCode)}</Item>
          <Item label="Labour">{w.labourMinutes > 0 ? formatMinutes(w.labourMinutes) : undefined}</Item>
          <Item label="Plan">
            {w.maintenancePlanId ? (
              <Link to={`/maintenance/plans/${w.maintenancePlanId}`}>
                {w.maintenancePlanName} ({formatDate(w.plannedFor)})
              </Link>
            ) : undefined}
          </Item>
          <Item label="Raised">{formatDateTime(w.createdAtUtc)}</Item>
          <Item label="Started">{w.startedAtUtc ? formatDateTime(w.startedAtUtc) : undefined}</Item>
          <Item label="Completed">{w.completedAtUtc ? formatDateTime(w.completedAtUtc) : undefined}</Item>
          <Item label="Verified">{w.verifiedAtUtc ? formatDateTime(w.verifiedAtUtc) : undefined}</Item>
        </dl>
        {w.description && <p className="prose">{w.description}</p>}
        {w.completionNotes && (
          <>
            <h3 className="section-label">Completion notes</h3>
            <p className="prose">{w.completionNotes}</p>
          </>
        )}
        {w.cancellationReason && (
          <>
            <h3 className="section-label">Cancelled</h3>
            <p className="prose">{w.cancellationReason}</p>
          </>
        )}
      </section>

      {w.tasks.length > 0 && <Checklist workOrder={w} onSaved={(u) => saved(u)} />}

      {w.canLogWork && <LogForm workOrder={w} onSaved={(u) => saved(u, 'Logged.')} />}

      <section className="card">
        <h2 className="card__title">Log</h2>
        <ol className="timeline">
          {w.logs.map((log) => (
            <li key={log.id} className="timeline__item">
              <div className="timeline__when muted small">{formatDateTime(log.createdAtUtc)}</div>
              <div>
                <strong>{describeLog(log)}</strong> <span className="muted small">{log.actorEmail ?? 'system'}</span>
                {log.notes && <div>{log.notes}</div>}
                {log.cost != null && <div className="muted small">{money(log.cost, w.currencyCode)}</div>}
              </div>
            </li>
          ))}
        </ol>
      </section>
    </div>
  )
}

function Item({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div>
      <dt>{label}</dt>
      <dd>{children ?? <span className="muted">—</span>}</dd>
    </div>
  )
}

function describeLog(log: WorkOrderLog): string {
  switch (log.type) {
    case 'StatusChange':
      return log.fromStatus ? `${humanize(log.fromStatus)} → ${humanize(log.toStatus ?? '')}` : humanize(log.toStatus ?? 'Created')
    case 'Labour':
      return `Labour: ${formatMinutes(log.labourMinutes ?? 0)}`
    case 'Part':
      return `Part: ${log.quantity ?? ''} × ${log.partDescription ?? ''}`
    case 'Assignment':
      return 'Assignment'
    default:
      return 'Note'
  }
}

function useSubmit(run: () => Promise<void>) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<ApiError | null>(null)

  async function submit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await run()
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'That could not be saved.'))
    } finally {
      setBusy(false)
    }
  }

  return { busy, error, submit }
}

function ActionPanel({
  workOrder,
  action,
  onCancel,
  onDone,
}: {
  workOrder: WorkOrderDetail
  action: WorkOrderAction
  onCancel: () => void
  onDone: (updated: WorkOrderDetail) => void
}) {
  const [notes, setNotes] = useState('')
  const meta = ACTIONS[action]
  const { busy, error, submit } = useSubmit(async () => {
    onDone(await maintenanceApi.act(workOrder.id, action, { notes: notes.trim() || null }))
  })

  return (
    <section className={`card ${meta.danger ? 'card--danger' : 'card--accent'}`}>
      <h2 className="card__title">{meta.label}</h2>
      {action === 'Complete' && workOrder.tasks.some((t) => !t.isDone) && (
        <Alert tone="info">
          <p>Every checklist item must be ticked before the job can be completed.</p>
        </Alert>
      )}
      {error && <ErrorState error={error} title={`Could not ${meta.label.toLowerCase()}`} />}
      <form onSubmit={submit} className="form-narrow">
        <TextAreaField
          label={meta.needsReason ? 'Reason *' : action === 'Complete' ? 'What was done' : 'Notes (optional)'}
          value={notes}
          maxLength={2000}
          onChange={(e) => setNotes(e.target.value)}
          error={error?.fieldError('notes')}
        />
        <div className="button-row">
          <SubmitButton busy={busy} busyLabel="Saving…">
            {meta.label}
          </SubmitButton>
          <button type="button" className="button button--ghost" onClick={onCancel}>
            Back
          </button>
        </div>
      </form>
    </section>
  )
}

function AssignPanel({ workOrder, onCancel, onDone }: { workOrder: WorkOrderDetail; onCancel: () => void; onDone: (w: WorkOrderDetail) => void }) {
  const assignees = useResource(() => maintenanceApi.assignees(workOrder.siteId), [workOrder.siteId])
  const [assigneeUserId, setAssigneeUserId] = useState(workOrder.assignedToUserId ?? '')
  const [vendorId, setVendorId] = useState(workOrder.assignedVendorId ?? '')
  const [notes, setNotes] = useState('')
  const { busy, error, submit } = useSubmit(async () => {
    onDone(
      await maintenanceApi.act(workOrder.id, 'Assign', {
        assigneeUserId: assigneeUserId || null,
        vendorId: vendorId || null,
        notes: notes.trim() || null,
      }),
    )
  })

  return (
    <section className="card card--accent">
      <h2 className="card__title">{workOrder.assignedToUserId || workOrder.assignedVendorId ? 'Reassign' : 'Assign'}</h2>
      {error && <ErrorState error={error} title="Could not assign" />}
      <form onSubmit={submit} className="form-narrow">
        <SelectField label="Technician" value={assigneeUserId} onChange={(e) => setAssigneeUserId(e.target.value)} error={error?.fieldError('assigneeUserId')}>
          <option value="">Nobody in-house</option>
          {assignees.data?.map((a) => (
            <option key={a.id} value={a.id}>
              {a.fullName}
              {a.jobTitle ? ` — ${a.jobTitle}` : ''} ({a.openWorkOrders} open)
            </option>
          ))}
        </SelectField>
        <VendorPicker value={vendorId} onChange={setVendorId} error={error?.fieldError('vendorId')} />
        <TextAreaField label="Notes (optional)" value={notes} maxLength={2000} onChange={(e) => setNotes(e.target.value)} />
        <div className="button-row">
          <SubmitButton busy={busy} busyLabel="Assigning…">
            Assign
          </SubmitButton>
          <button type="button" className="button button--ghost" onClick={onCancel}>
            Back
          </button>
        </div>
      </form>
    </section>
  )
}

function Checklist({ workOrder, onSaved }: { workOrder: WorkOrderDetail; onSaved: (w: WorkOrderDetail) => void }) {
  const [error, setError] = useState<unknown>(null)
  const editable = workOrder.canLogWork && ['Assigned', 'InProgress', 'OnHold'].includes(workOrder.status)
  const done = workOrder.tasks.filter((t) => t.isDone).length

  async function toggle(taskId: string, isDone: boolean) {
    setError(null)
    try {
      onSaved(await maintenanceApi.setTask(workOrder.id, taskId, isDone))
    } catch (cause) {
      setError(cause)
    }
  }

  return (
    <section className="card">
      <div className="card__body--row">
        <h2 className="card__title">Checklist</h2>
        <span className="muted small">
          {done} of {workOrder.tasks.length} done
        </span>
      </div>
      {error !== null && <ErrorState error={error} title="Could not update the checklist" />}
      <ul className="plain-list">
        {workOrder.tasks.map((task) => (
          <li key={task.id}>
            <label className="checkbox">
              <input type="checkbox" checked={task.isDone} disabled={!editable} onChange={(e) => void toggle(task.id, e.target.checked)} />
              <span>
                {task.sequence}. {task.description}
                {task.doneAtUtc && <span className="checkbox__hint">Done {formatDateTime(task.doneAtUtc)}</span>}
              </span>
            </label>
          </li>
        ))}
      </ul>
    </section>
  )
}

function LogForm({ workOrder, onSaved }: { workOrder: WorkOrderDetail; onSaved: (w: WorkOrderDetail) => void }) {
  const [type, setType] = useState<'Note' | 'Labour' | 'Part'>('Note')
  const [form, setForm] = useState({ notes: '', minutes: '', part: '', quantity: '1', unitCost: '', cost: '' })
  const { busy, error, submit } = useSubmit(async () => {
    const updated = await maintenanceApi.addLog(workOrder.id, {
      type,
      notes: form.notes.trim() || null,
      labourMinutes: type === 'Labour' ? numberOrNull(form.minutes) : null,
      partDescription: type === 'Part' ? form.part.trim() || null : null,
      quantity: type === 'Part' ? numberOrNull(form.quantity) : null,
      unitCost: type === 'Part' ? numberOrNull(form.unitCost) : null,
      cost: type !== 'Part' ? numberOrNull(form.cost) : null,
    })
    setForm({ notes: '', minutes: '', part: '', quantity: '1', unitCost: '', cost: '' })
    onSaved(updated)
  })

  return (
    <section className="card">
      <h2 className="card__title">Log work</h2>
      {error && <ErrorState error={error} title="Could not add to the log" />}
      <form onSubmit={submit} noValidate>
        <div className="form-grid">
          <SelectField label="Entry" value={type} onChange={(e) => setType(e.target.value as typeof type)}>
            <option value="Note">Note</option>
            <option value="Labour">Time spent</option>
            <option value="Part">Part used</option>
          </SelectField>
          {type === 'Labour' && (
            <Field label="Minutes *" type="number" min="1" value={form.minutes} onChange={(e) => setForm({ ...form, minutes: e.target.value })} error={error?.fieldError('labourMinutes')} />
          )}
          {type === 'Part' && (
            <>
              <Field label="Part *" maxLength={200} value={form.part} onChange={(e) => setForm({ ...form, part: e.target.value })} error={error?.fieldError('partDescription')} />
              <Field label="Quantity *" type="number" min="0.001" step="any" value={form.quantity} onChange={(e) => setForm({ ...form, quantity: e.target.value })} />
              <Field label="Unit cost" type="number" min="0" step="0.01" value={form.unitCost} onChange={(e) => setForm({ ...form, unitCost: e.target.value })} />
            </>
          )}
          {type !== 'Part' && (
            <Field label="Cost (optional)" type="number" min="0" step="0.01" value={form.cost} onChange={(e) => setForm({ ...form, cost: e.target.value })} />
          )}
        </div>
        <TextAreaField label={type === 'Note' ? 'Note *' : 'Notes'} value={form.notes} maxLength={4000} onChange={(e) => setForm({ ...form, notes: e.target.value })} error={error?.fieldError('notes')} />
        <SubmitButton busy={busy} busyLabel="Saving…">
          Add to log
        </SubmitButton>
      </form>
    </section>
  )
}
