// Presentation-only tone for workflow status codes. The backend state machines stay authoritative;
// this only chooses a consistent badge colour, and unknown codes fall back to a neutral tone.
const tones = {
  success: ['ACTIVE', 'APPROVED', 'ISSUED', 'DELIVERED', 'COMPLETED', 'SUBMITTED', 'CONFIRMED'],
  info: ['IN_PROGRESS', 'DISPATCHED', 'INVITED'],
  warning: ['PENDING', 'PENDING_APPROVAL', 'MODIFICATION_REQUESTED'],
  danger: ['REJECTED', 'CANCELLED', 'REVOKED'],
}
const byStatus = new Map(Object.entries(tones).flatMap(([tone, codes]) => codes.map(code => [code, tone])))

export const statusTone = status => byStatus.get(status) ?? 'neutral'

// Decorative illustration per empty-state context; files live in web/public/images.
export const emptyIllustrations = Object.freeze({
  records: 'empty-records.svg',
  search: 'empty-search.svg',
  inbox: 'empty-inbox.svg',
  delivery: 'empty-delivery.svg',
})
export const emptyIllustration = variant => emptyIllustrations[variant] ?? emptyIllustrations.records
