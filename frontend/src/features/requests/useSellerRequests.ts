import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiGet, apiPost } from '../../api/client'
import { useCurrentUser } from '../auth/useCurrentUser'

export type SellerRequest = {
  id: number
  serviceId: number
  serviceTitle: string
  buyerId: string
  message: string
  budget: number | null
  preferredDate: string | null
  status: string
  createdAt: string
  finalPrice: number | null
  deliveryDate: string | null
  declineReason: string | null
}

export type AcceptValues = { finalPrice: number; deliveryDate: string }

export function useSellerRequests() {
  const { data: user } = useCurrentUser()
  return useQuery({
    queryKey: ['seller-requests', user?.id, 'list', 'all'],
    enabled: !!user?.id,
    queryFn: () => apiGet<SellerRequest[]>('/seller/requests'),
  })
}

function useSellerDecision<T>(path: (id: number) => string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, body }: { id: number; body: T }) =>
      apiPost<SellerRequest>(path(id), body),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['seller-requests'] })
      queryClient.invalidateQueries({ queryKey: ['orders'] })
    },
  })
}

export const useAcceptRequest = () =>
  useSellerDecision<AcceptValues>((id) => `/seller/requests/${id}/accept`)

export const useDeclineRequest = () =>
  useSellerDecision<{ reason: string | null }>(
    (id) => `/seller/requests/${id}/decline`,
  )
