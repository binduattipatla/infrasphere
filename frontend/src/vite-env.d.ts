/// <reference types="vite/client" />

interface ImportMetaEnv {
  /**
   * Base URL of the InfraSphere API, including the version segment.
   * Defaults to `/api/v1`, which the dev server proxies to the backend.
   */
  readonly VITE_API_BASE_URL?: string
}

interface ImportMeta {
  readonly env: ImportMetaEnv
}
