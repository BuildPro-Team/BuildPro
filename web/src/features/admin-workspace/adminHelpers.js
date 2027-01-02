import { useCallback } from 'react'
import { followLink } from '../../app/navigation.js'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { adminPageSizes } from './adminApi.js'

/** In-app navigation for absolute Admin links; the preview's hash links keep the browser's default behavior. */
export function followAdminLink(event) { if (event.currentTarget.getAttribute('href')?.startsWith('/')) followLink(event) }

/** Organization options for filters and the provisioning preview (first page of the directory, server-capped). */
export function useOrganizationOptions(source) {
  const load = useCallback(signal => source.organizations({ page: 1, pageSize: adminPageSizes.filterOptions }, signal), [source])
  return useProjectRead(load).data?.data ?? []
}
