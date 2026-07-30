/**
 * Builds a query string from a flat object, leaving out empty values so the API applies
 * its own defaults rather than receiving `?status=&page=`.
 */
export function toQueryString(params: object): string {
  const search = new URLSearchParams()

  for (const [key, value] of Object.entries(params)) {
    if (value === undefined || value === null || value === '') continue
    search.set(key, String(value))
  }

  const text = search.toString()
  return text ? `?${text}` : ''
}
