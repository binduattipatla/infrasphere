import { useState } from 'react'
import type { FormEvent, ReactNode } from 'react'
import { Link, useParams } from 'react-router-dom'
import { ApiError } from '@/api/errors'
import { helpdeskApi } from '@/api/helpdesk'
import type { ServiceRequestAction, ServiceRequestDetail } from '@/api/types'
import { PriorityBadge, RequestStatusBadge, WorkOrderStatusBadge } from '@/components/AssetBadges'
import { Alert, SubmitButton } from '@/components/Form'
import { Badge, CheckboxField, ErrorState, LoadingState, PageHeader, SelectField, TextAreaField, formatDateTime } from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

const ACTIONS: Record<ServiceRequestAction, { label: string; needsNotes: boolean; notesLabel?: string; danger?: boolean }> = {
  Assign: { label: 'Assign', needsNotes: false },
  Start: { label: 'Start work', needsNotes: false },
  AwaitRequester: { label: 'Wait for requester', needsNotes: false, notesLabel: 'What do you need from them?' },
  AwaitParts: { label: 'Wait for parts', needsNotes: false, notesLabel: 'What is it waiting on?' },
  Resume: { label: 'Resume', needsNotes: false },
  Resolve: { label: 'Resolve', needsNotes: true, notesLabel: 'How was it resolved? The requester sees this.' },
  Reopen: { label: 'Reopen', needsNotes: true, notesLabel: 'What is still wrong?' },
  Close: { label: 'Close', needsNotes: false },
  Cancel: { label: 'Cancel request', needsNotes: false, danger: true },
}

function minutes(m: number): string {
  if (m < 60) return `${m} min`
  const h = Math.floor(m / 60)
  return h < 48 ? `${h} h ${m % 60 ? `${m % 60} min` : ''}`.trim() : `${Math.round(h / 24)} days`
}

export function RequestDetailPage() {
  const { id = '' } = useParams()
  const request = useResource(() => helpdeskApi.get(id), [id])
  const [pending, setPending] = useState<ServiceRequestAction | 'Escalate' | null>(null)

  if (request.loading && !request.data) return <LoadingState />
  if (request.error || !request.data) return <ErrorState error={request.error} title="Could not load this request" />

  const r = request.data

  function saved(updated: ServiceRequestDetail) {
    request.setData(updated)
    setPending(null)
  }

  return (
    <div className="stack">
      <p className="small">
        <Link to="/helpdesk">← Requests</Link>
      </p>

      <PageHeader
        title={
          <>
            <span className="mono">{r.reference}</span> · {r.title}
          </>
        }
        subtitle={
          <span className="badge-row">
            <RequestStatusBadge status={r.status} />
            <PriorityBadge priority={r.priority} />
            <span>{r.categoryName}</span>
            <span>
              {r.siteName}
              {r.locationPath ? ` · ${r.locationPath}` : ''}
            </span>
          </span>
        }
        actions={
          <>
            {r.canEscalate && (
              <button type="button" className="button button--ghost" onClick={() => setPending('Escalate')}>
                Raise work order
              </button>
            )}
            {r.availableActions.map((a) => (
              <button key={a} type="button" className={`button ${ACTIONS[a].danger ? 'button--danger' : 'button--ghost'}`} onClick={() => setPending(a)}>
                {ACTIONS[a].label}
              </button>
            ))}
          </>
        }
      />

      {pending === 'Escalate' && <EscalatePanel request={r} onCancel={() => setPending(null)} onDone={saved} />}
      {pending === 'Assign' && <AssignPanel request={r} onCancel={() => setPending(null)} onDone={saved} />}
      {pending && pending !== 'Assign' && pending !== 'Escalate' && (
        <ActionPanel request={r} action={pending} onCancel={() => setPending(null)} onDone={saved} />
      )}

      {r.workOrderId && (
        <Alert tone="info" title="Passed to maintenance">
          <p>
            Work order <Link to={`/maintenance/work-orders/${r.workOrderId}`}>{r.workOrderReference}</Link>{' '}
            {r.workOrderStatus && <WorkOrderStatusBadge status={r.workOrderStatus} />} — this request is resolved when that work is completed.
          </p>
        </Alert>
      )}

      {r.status === 'Resolved' && r.resolutionNotes && (
        <Alert tone="success" title="Resolved">
          <p>{r.resolutionNotes}</p>
        </Alert>
      )}

      {r.canRate && <RatingCard request={r} onSaved={saved} />}

      <section className="card">
        <h2 className="card__title">Service level</h2>
        <dl className="detail-grid">
          <Item label="Raised">{formatDateTime(r.createdAtUtc)}</Item>
          <Item label="Response due">
            {r.responseDueAtUtc ? formatDateTime(r.responseDueAtUtc) : undefined}{' '}
            {r.isResponseBreached && <Badge tone="danger">Missed</Badge>}
          </Item>
          <Item label="First response">{r.firstRespondedAtUtc ? formatDateTime(r.firstRespondedAtUtc) : undefined}</Item>
          <Item label="Resolution due">
            {r.resolutionDueAtUtc ? formatDateTime(r.resolutionDueAtUtc) : undefined}{' '}
            {r.isResolutionBreached && <Badge tone="danger">Breached</Badge>}
            {r.isPaused && <Badge>Clock paused</Badge>}
          </Item>
          <Item label="Time used">
            {r.resolutionTargetMinutes ? `${minutes(r.elapsedActiveMinutes)} of ${minutes(r.resolutionTargetMinutes)}` : minutes(r.elapsedActiveMinutes)}
          </Item>
          <Item label="Paused for">{r.pausedMinutes > 0 ? minutes(r.pausedMinutes) : undefined}</Item>
          <Item label="Requested by">{r.requesterName ?? r.requesterEmail}</Item>
          <Item label="Assigned to">{r.assignedToName}</Item>
          <Item label="Asset">
            {r.assetId ? (
              <Link to={`/assets/${r.assetId}`}>
                <span className="mono">{r.assetTag}</span> {r.assetName}
              </Link>
            ) : undefined}
          </Item>
        </dl>
        {r.description && <p className="prose">{r.description}</p>}
      </section>

      <Conversation request={r} onSaved={saved} />
    </div>
  )
}

function Item({ label, children }: { label: string; children: ReactNode }) {
  const empty = children === undefined || children === null || children === ''
  return (
    <div>
      <dt>{label}</dt>
      <dd>{empty ? <span className="muted">—</span> : children}</dd>
    </div>
  )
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
  request,
  action,
  onCancel,
  onDone,
}: {
  request: ServiceRequestDetail
  action: ServiceRequestAction
  onCancel: () => void
  onDone: (r: ServiceRequestDetail) => void
}) {
  const [notes, setNotes] = useState('')
  const meta = ACTIONS[action]
  const { busy, error, submit } = useSubmit(async () => onDone(await helpdeskApi.act(request.id, action, { notes: notes.trim() || null })))

  return (
    <section className={`card ${meta.danger ? 'card--danger' : 'card--accent'}`}>
      <h2 className="card__title">{meta.label}</h2>
      {(action === 'AwaitRequester' || action === 'AwaitParts') && (
        <p className="muted">The SLA clock stops until work resumes{action === 'AwaitRequester' ? ' — or the requester replies' : ''}.</p>
      )}
      {error && <ErrorState error={error} title={`Could not ${meta.label.toLowerCase()}`} />}
      <form onSubmit={submit} className="form-narrow">
        <TextAreaField
          label={(meta.notesLabel ?? 'Notes') + (meta.needsNotes ? ' *' : ' (optional)')}
          maxLength={4000}
          value={notes}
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

function AssignPanel({ request, onCancel, onDone }: { request: ServiceRequestDetail; onCancel: () => void; onDone: (r: ServiceRequestDetail) => void }) {
  const agents = useResource(() => helpdeskApi.agents(request.siteId), [request.siteId])
  const [assignee, setAssignee] = useState(request.assignedToUserId ?? '')
  const { busy, error, submit } = useSubmit(async () => onDone(await helpdeskApi.act(request.id, 'Assign', { assigneeUserId: assignee || null })))

  return (
    <section className="card card--accent">
      <h2 className="card__title">Assign</h2>
      {error && <ErrorState error={error} title="Could not assign" />}
      <form onSubmit={submit} className="form-narrow">
        <SelectField label="Agent" value={assignee} onChange={(e) => setAssignee(e.target.value)} error={error?.fieldError('assigneeUserId')}>
          <option value="">Choose someone</option>
          {agents.data?.map((a) => (
            <option key={a.id} value={a.id}>
              {a.fullName} ({a.openWorkOrders} open)
            </option>
          ))}
        </SelectField>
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

function EscalatePanel({ request, onCancel, onDone }: { request: ServiceRequestDetail; onCancel: () => void; onDone: (r: ServiceRequestDetail) => void }) {
  const [description, setDescription] = useState(request.description ?? '')
  const { busy, error, submit } = useSubmit(async () => onDone(await helpdeskApi.escalate(request.id, { description: description.trim() || null })))

  return (
    <section className="card card--accent">
      <h2 className="card__title">Raise a work order</h2>
      <p className="muted">The work order is raised at this site{request.assetTag ? ` against ${request.assetTag}` : ''}. When it is completed, this request is resolved automatically.</p>
      {error && <ErrorState error={error} title="Could not raise the work order" />}
      <form onSubmit={submit} className="form-narrow">
        <TextAreaField label="Instructions for maintenance" rows={4} maxLength={4000} value={description} onChange={(e) => setDescription(e.target.value)} />
        <div className="button-row">
          <SubmitButton busy={busy} busyLabel="Raising…">
            Raise work order
          </SubmitButton>
          <button type="button" className="button button--ghost" onClick={onCancel}>
            Back
          </button>
        </div>
      </form>
    </section>
  )
}

function RatingCard({ request, onSaved }: { request: ServiceRequestDetail; onSaved: (r: ServiceRequestDetail) => void }) {
  const [rating, setRating] = useState(0)
  const [comment, setComment] = useState('')
  const { busy, error, submit } = useSubmit(async () => onSaved(await helpdeskApi.rate(request.id, rating, comment.trim() || null)))

  return (
    <section className="card">
      <h2 className="card__title">How did we do?</h2>
      {error && <ErrorState error={error} title="Could not save your rating" />}
      <form onSubmit={submit} className="form-narrow">
        <div className="rating" role="radiogroup" aria-label="Rating out of 5">
          {[1, 2, 3, 4, 5].map((n) => (
            <button
              key={n}
              type="button"
              role="radio"
              aria-checked={rating === n}
              className={`rating__star ${n <= rating ? 'rating__star--on' : ''}`}
              onClick={() => setRating(n)}
            >
              ★<span className="visually-hidden">{n}</span>
            </button>
          ))}
        </div>
        <TextAreaField label="Comment (optional)" maxLength={2000} value={comment} onChange={(e) => setComment(e.target.value)} />
        <button type="submit" className="button button--primary" disabled={busy || rating === 0}>
          {busy ? 'Saving…' : 'Send rating'}
        </button>
      </form>
    </section>
  )
}

function Conversation({ request, onSaved }: { request: ServiceRequestDetail; onSaved: (r: ServiceRequestDetail) => void }) {
  const [body, setBody] = useState('')
  const [internal, setInternal] = useState(false)
  const { busy, error, submit } = useSubmit(async () => {
    const updated = await helpdeskApi.comment(request.id, body.trim(), internal)
    setBody('')
    onSaved(updated)
  })

  return (
    <section className="card">
      <h2 className="card__title">Conversation</h2>
      {request.comments.length === 0 ? (
        <p className="muted">No messages yet.</p>
      ) : (
        <ol className="timeline">
          {request.comments.map((c) => (
            <li key={c.id} className="timeline__item">
              <div className="timeline__when muted small">{formatDateTime(c.createdAtUtc)}</div>
              <div>
                <strong>{c.authorName ?? c.actorEmail ?? 'System'}</strong>{' '}
                {c.fromRequester ? <Badge>Requester</Badge> : <Badge tone="info">Helpdesk</Badge>} {c.isInternal && <Badge tone="warning">Internal</Badge>}
                <div className="prose">{c.body}</div>
              </div>
            </li>
          ))}
        </ol>
      )}

      {request.canComment && (
        <form onSubmit={submit} noValidate>
          {error && <ErrorState error={error} title="Could not send your message" />}
          <TextAreaField label="Add a message" rows={3} maxLength={4000} value={body} onChange={(e) => setBody(e.target.value)} />
          {request.canCommentInternally && (
            <CheckboxField label="Internal note" hint="Visible to the helpdesk only." checked={internal} onChange={setInternal} />
          )}
          <button type="submit" className="button button--primary" disabled={busy || !body.trim()}>
            {busy ? 'Sending…' : 'Send'}
          </button>
        </form>
      )}
    </section>
  )
}
