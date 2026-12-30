import {
  keepPreviousData,
  useMutation,
  useQuery,
  useQueryClient,
} from '@tanstack/react-query'
import { apiDelete, apiGet, apiPost } from '../../api/client'
import { keycloak } from '../auth/keycloak'
import { useCurrentUser } from '../auth/useCurrentUser'
import type { SellerProfile } from './useServices'

type FollowingSellerResponse = {
  userId: string
}

export type FollowingFeedItem = {
  averageRating: number | null
  reviewCount: number
  id: number
  sellerUserId: string
  title: string
  description: string
  category: string
  minimumPrice: number
  maximumPrice: number
}

export type FollowingFeedUsers = {
  userId: string
  displayName: string
  profilePhoto: string
}

export function useIsFollowing(sellerId: string) {
  const { data: currentUser } = useCurrentUser()
  const isLoggedIn = keycloak.authenticated
  const isBuyer = currentUser?.roles.includes('Buyer')

  return (
    useQuery({
      queryKey: ['me', 'following'],
      queryFn: () => apiGet<FollowingSellerResponse[]>('/me/following'),
      enabled: isLoggedIn && isBuyer,
      select: (sellers) => sellers.some((seller) => seller.userId === sellerId),
    }).data ?? false
  )
}

export function useFollowMutation(sellerId: string) {
  const queryClient = useQueryClient()
  const isFollowing = useIsFollowing(sellerId)

  return useMutation({
    mutationFn: () =>
      isFollowing
        ? apiDelete(`/me/following/${encodeURIComponent(sellerId)}`)
        : apiPost(`/me/following/${encodeURIComponent(sellerId)}`),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['me', 'following'] })
      queryClient.invalidateQueries({ queryKey: ['sellers', sellerId] })
    },
  })
}

export function useFollowingFeed() {
  return useQuery({
    queryKey: ['me', 'following', 'feed'],
    queryFn: () => apiGet<FollowingFeedItem[]>('/me/following/feed'),
    placeholderData: keepPreviousData,
  })
}

export function useFollowingFeedUsers() {
  return useQuery({
    queryKey: ['me', 'following', 'users'],
    queryFn: async (): Promise<FollowingFeedUsers[]> => {
      const following = await apiGet<FollowingSellerResponse[]>('/me/following')

      return Promise.all(
        following.map(async ({ userId }) => {
          const profile = await apiGet<SellerProfile>(
            `/sellers/${encodeURIComponent(userId)}`,
          )
          return {
            userId,
            displayName: profile.displayName,
            profilePhoto: profile.profilePhoto,
          }
        }),
      )
    },
    placeholderData: keepPreviousData,
  })
}
