import { Link } from 'react-router-dom'

/**
 * Stands in for a module that later sprints will build.
 *
 * It exists now so the permission-gated navigation has somewhere to go and can actually be
 * exercised: sign in as different roles and the reachable set of pages changes.
 */
export function PlaceholderPage({ title, sprint }: { title: string; sprint: string }) {
  return (
    <section className="card">
      <h1 className="card__title">{title}</h1>
      <p className="muted">
        This module is scheduled for {sprint}. Your account has the permission to reach it,
        which is why the link appeared in the navigation.
      </p>
      <p className="muted small">
        <Link to="/">Back to overview</Link>
      </p>
    </section>
  )
}

export function NotFoundPage() {
  return (
    <div className="page-centre">
      <div className="card card--narrow">
        <h1 className="card__title">Page not found</h1>
        <p className="muted">That address does not match anything in InfraSphere.</p>
        <p className="muted small">
          <Link to="/">Back to overview</Link>
        </p>
      </div>
    </div>
  )
}
