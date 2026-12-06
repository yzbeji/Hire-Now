import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiGet, apiPut } from '../../api/client'

export const maxTermsLength = 10_000

export type Terms = { markdown: string }

export function useSellerTerms(sellerId: string) {
    return useQuery<Terms>({
    queryKey: ['terms', 'seller', sellerId],
    queryFn: () =>
        apiGet<Terms>(`/sellers/${encodeURIComponent(sellerId)}/terms`),
    enabled: Boolean(sellerId),
    })
}

export function useMyTerms() {
    return useQuery<Terms>({
    queryKey: ['terms', 'mine'],
    queryFn: () => apiGet<Terms>('/me/terms'),
    })
}

export function useSaveMyTerms() {
    const queryClient = useQueryClient()
    return useMutation({
    mutationFn: (markdown: string) => apiPut<Terms>('/me/terms', { markdown }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['terms'] }),
    })
}