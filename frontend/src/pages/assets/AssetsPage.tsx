import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { assetsApi, sitesApi } from '@/api/assets'
import { ASSET_STATUSES, CRITICALITIES } from '@/api/types'
import type { AssetCriticality, AssetSearchQuery, AssetStatus } from '@/api/types'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'
import { AssetStatusBadge, CriticalityBadge } from '@/components/AssetBadges'
import { Field } from '@/components/Form'
import { CheckboxField, ErrorState, LoadingState, PageHeader, Pagination, SelectField, humanize } from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

const SORTS: Array<{ value: NonNullable<AssetSearchQuery['sortBy']>; label: string }> = [
  { value: 'assetTag', label: 'Tag' },
  { value: 'name', label: 'Name' },
  { value: 'status', label: 'Status' },
  { value: 'criticality', label: 'Criticality' },
  { value: 'updatedAt', label: 'Last changed' },
  { value: 'createdAt', label: 'Registered' },
]

/**
 * The asset register.
 *
 * Filters live in the URL, so a filtered view can be bookmarked or shared, and the back
 * button returns to the same page of results after opening an asset.
 */
export function AssetsPage() {
  const { hasPermission } = useAuth()
  const [params, setParams] = useSearchParams()
  const [searchText, setSearchText] = useState(params.get('search') ?? '')

  const query: AssetSearchQuery = {
    search: params.get('search') ?? undefined,
    siteId: params.get('siteId') ?? undefined,
    categoryId: params.get('categoryId') ?? undefined,
    status: (params.get('status') as AssetStatus | null) ?? undefined,
    criticality: (params.get('criticality') as AssetCriticality | null) ?? undefined,
    includeRetired: params.get('includeRetired') === 'true' || undefined,
    sortBy: (params.get('sortBy') as AssetSearchQuery['sortBy'] | null) ?? undefined,
    sortDescending: params.get('sortDescending') === 'true' || undefined,
    page: Number(params.get('page') ?? '1') || 1,
    pageSize: 25,
  }

  const key = params.toString()
  const assets = useResource((signal) => assetsApi.search(query, signal), [key])
  const sites = useResource(() => sitesApi.accessible(), [])
  const categories = useResource(() => assetsApi.categories(), [])

  function setFilter(name: string, value: string | undefined) {
    const next = new URLSearchParams(params)
    if (value) next.set(name, value)
    else next.delete(name)
    // Any change of filter starts again from the first page.
    if (name !== 'page') next.delete('page')
    setParams(next, { replace: name !== 'page' })
  }

  function handleSearch(event: FormEvent) {
    event.preventDefault()
    setFilter('search', searchText.trim() || undefined)
  }

  return (
    <div className="stack">
      <PageHeader
        title="Assets"
        subtitle="Everything the organisation maintains, at the sites you have access to."
        actions={
          <>
            <Link className="button button--ghost" to="/assets/categories">
              Categories
            </Link>
            {hasPermission(Permissions.assets.create) && (
              <Link className="button button--primary" to="/assets/new">
                Register asset
              </Link>
            )}
          </>
        }
      />

      <section className="card">
        <form className="filter-bar" onSubmit={handleSearch} role="search">
          <Field
            label="Search"
            placeholder="Tag, name, serial, model…"
            value={searchText}
            onChange={(e) => setSearchText(e.target.value)}
          />

          <SelectField label="Site" value={query.siteId ?? ''} onChange={(e) => setFilter('siteId', e.target.value || undefined)}>
            <option value="">All my sites</option>
            {sites.data?.map((site) => (
              <option key={site.id} value={site.id}>
                {site.code} — {site.name}
              </option>
            ))}
          </SelectField>

          <SelectField label="Category" value={query.categoryId ?? ''} onChange={(e) => setFilter('categoryId', e.target.value || undefined)}>
            <option value="">All categories</option>
            {categories.data?.map((category) => (
              <option key={category.id} value={category.id}>
                {'  '.repeat(category.depth)}
                {category.name}
              </option>
            ))}
          </SelectField>

          <SelectField label="Status" value={query.status ?? ''} onChange={(e) => setFilter('status', e.target.value || undefined)}>
            <option value="">Any status</option>
            {ASSET_STATUSES.map((status) => (
              <option key={status} value={status}>
                {humanize(status)}
              </option>
            ))}
          </SelectField>

          <SelectField
            label="Criticality"
            value={query.criticality ?? ''}
            onChange={(e) => setFilter('criticality', e.target.value || undefined)}
          >
            <option value="">Any criticality</option>
            {CRITICALITIES.map((c) => (
              <option key={c} value={c}>
                {c}
              </option>
            ))}
          </SelectField>

          <SelectField label="Sort by" value={query.sortBy ?? 'assetTag'} onChange={(e) => setFilter('sortBy', e.target.value)}>
            {SORTS.map((sort) => (
              <option key={sort.value} value={sort.value}>
                {sort.label}
              </option>
            ))}
          </SelectField>

          <div className="filter-bar__toggles">
            <CheckboxField
              label="Descending"
              checked={query.sortDescending === true}
              onChange={(checked) => setFilter('sortDescending', checked ? 'true' : undefined)}
            />
            <CheckboxField
              label="Include retired"
              checked={query.includeRetired === true}
              onChange={(checked) => setFilter('includeRetired', checked ? 'true' : undefined)}
            />
            <button type="submit" className="button button--primary">
              Search
            </button>
          </div>
        </form>
      </section>

      <section className="card card--flush">
        {assets.error ? (
          <div className="card__body">
            <ErrorState error={assets.error} title="Could not load assets" />
          </div>
        ) : assets.loading && !assets.data ? (
          <LoadingState label="Loading assets…" />
        ) : assets.data && assets.data.items.length === 0 ? (
          <div className="empty-state">
            <p>No assets match these filters.</p>
            {hasPermission(Permissions.assets.create) && (
              <Link to="/assets/new">Register the first one</Link>
            )}
          </div>
        ) : (
          assets.data && (
            <>
              <div className="table-wrap">
                <table className="table">
                  <thead>
                    <tr>
                      <th scope="col">Tag</th>
                      <th scope="col">Name</th>
                      <th scope="col">Category</th>
                      <th scope="col">Site</th>
                      <th scope="col">Location</th>
                      <th scope="col">Status</th>
                      <th scope="col">Criticality</th>
                    </tr>
                  </thead>
                  <tbody>
                    {assets.data.items.map((asset) => (
                      <tr key={asset.id}>
                        <td>
                          <Link className="mono" to={`/assets/${asset.id}`}>
                            {asset.assetTag}
                          </Link>
                        </td>
                        <td>
                          {asset.name}
                          {(asset.manufacturer || asset.model) && (
                            <div className="muted small">{[asset.manufacturer, asset.model].filter(Boolean).join(' ')}</div>
                          )}
                        </td>
                        <td>{asset.categoryName}</td>
                        <td title={asset.siteName}>{asset.siteCode}</td>
                        <td>{asset.locationName ?? <span className="muted">Not placed</span>}</td>
                        <td>
                          <AssetStatusBadge status={asset.status} />
                        </td>
                        <td>
                          <CriticalityBadge criticality={asset.criticality} />
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <div className="card__body">
                <Pagination
                  page={assets.data.page}
                  totalPages={assets.data.totalPages}
                  totalCount={assets.data.totalCount}
                  onChange={(page) => setFilter('page', String(page))}
                />
              </div>
            </>
          )
        )}
      </section>
    </div>
  )
}
