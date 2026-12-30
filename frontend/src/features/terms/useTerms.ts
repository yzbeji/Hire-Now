import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiGet, apiPut } from '../../api/client'

export const maxTermsLength = 10_000

type Profile = {
  userId: string
  displayName: string
  bio: string
  location: string
  profilePhoto: string
  terms: string
}

export type Terms = { markdown: string }


export function useSellerTerms(sellerId: string) {
    return useQuery({
    queryKey: ['profile', sellerId],
    queryFn: async () =>{
    const profile = await apiGet<Profile>(
        `/profiles/${encodeURIComponent(sellerId)}`,
    )
    return { markdown: profile.terms ?? '' }
    },
    enabled: Boolean(sellerId),
})
}

export function useMyTerms() {
    return useQuery({
    queryKey: ['profile', 'me'],
    queryFn: async () => {
        const profile = await apiGet<Profile>('/me/profile')
        return { markdown: profile.terms ?? '' }
    },
    })
}

export function useSaveMyTerms() {
    const queryClient = useQueryClient()
    return useMutation({
    mutationFn: async (markdown: string) => {
    const profile = await apiGet<Profile>('/me/profile')
    return apiPut<Profile>('/me/profile', { ...profile, terms: markdown })
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['profile'] }),
})
}