import { useMutation, useQuery } from '@tanstack/react-query'
import { apiGet, apiPost } from '../../api/client'

export type PayoutStatus = 'NotConnected' | 'Pending' | 'Active'

export const payoutStatusLabels: Record<PayoutStatus, string> = {
  NotConnected: 'Not connected',
  Pending: 'Pending',
  Active: 'Active',
}

/** With waitForStripe, checks every few seconds while the account is Pending, after the seller returns from Stripe. */
export function usePayoutStatus({ waitForStripe = false } = {}) {
  return useQuery({
    queryKey: ['payouts'],
    queryFn: () => apiGet<{ status: PayoutStatus }>('/me/payouts'),
    select: (data) => data.status,
    refetchInterval: (query) =>
      waitForStripe &&
      query.state.data?.status === 'Pending' &&
      query.state.dataUpdateCount < 20
        ? 3000
        : false,
  })
}

/** Gets a fresh Stripe onboarding link and leaves the app for it. Links expire after a few minutes. */
export function useStartOnboarding() {
  return useMutation({
    mutationFn: () => apiPost<{ url: string }>('/me/payouts/onboarding-link'),
    onSuccess: ({ url }) => window.location.assign(url),
  })
}
