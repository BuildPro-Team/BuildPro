const STRONG_CATALOG_ETAG = /^"(mc-v1|m-v1)\.[A-Za-z0-9_-]{43}"$/u

export function isStrongCatalogEtag(value, expectedPrefix) {
  if (expectedPrefix !== 'mc-v1' && expectedPrefix !== 'm-v1') return false
  return typeof value === 'string'
    && value.startsWith(`"${expectedPrefix}.`)
    && STRONG_CATALOG_ETAG.test(value)
}
