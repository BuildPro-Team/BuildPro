import { useCallback } from 'react'
import { followLink } from '../../app/navigation.js'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { adminPageSizes } from './adminApi.js'

/** In-app navigation for Admin links. */
export function followAdminLink(event) { if (event.currentTarget.getAttribute('href')?.startsWith('/')) followLink(event) }

/** Organization options for the user-directory filter (first server-capped page). */
export function useOrganizationOptions(source) {
  const load = useCallback(signal => source.organizations({ page: 1, pageSize: adminPageSizes.filterOptions }, signal), [source])
  return useProjectRead(load).data?.data ?? []
}
