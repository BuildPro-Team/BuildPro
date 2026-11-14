const defaultApiBaseUrl = 'http://localhost:5090'

export function normalizeApiBaseUrl(value) {
  const baseUrl = (value || defaultApiBaseUrl).trim()
  return baseUrl.replace(/\/+$/, '')
}

export function getApiBaseUrl() {
  return normalizeApiBaseUrl(import.meta.env?.VITE_API_BASE_URL)
}

export function buildApiUrl(path, baseUrl = getApiBaseUrl()) {
  const normalizedPath = path.startsWith('/') ? path : `/${path}`
  // VITE_API_BASE_URL=/ normalizes to empty: retain same-origin root paths.
  if (baseUrl === '') return normalizedPath
  return `${normalizeApiBaseUrl(baseUrl)}${normalizedPath}`
}

export async function getHealth({ signal } = {}) {
  let response

  try {
    response = await fetch(buildApiUrl('/api/v1/health'), {
      headers: { Accept: 'application/json' },
      signal,
    })
  } catch (error) {
    if (error.name === 'AbortError') throw error
    throw new Error('The BuildPro API is not reachable.')
  }

  if (!response.ok) {
    throw new Error(`The BuildPro API returned HTTP ${response.status}.`)
  }

  return response.json()
}
