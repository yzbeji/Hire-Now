import type { Review } from '../reviews/ReviewList'
import { useEffect, useState } from 'react'
import { keepPreviousData, useQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { apiDelete, apiGet, apiPost } from '../../api/client'

export type ServiceSummary = {
  id: number
  title: string
  category: string
  createdAt: string
  minimumPrice: number
  maximumPrice: number
  coverImageUrl: string | null
  averageRating: number | null
  reviewCount: number
}

export type SellerProfile = {
  reviews?: Review[]
  userId: string
  displayName: string
  bio: string
  location: string
  profilePhoto: string
  followerCount: number
  averageRating: number | null
  reviewCount: number
  completedOrders: number
  services: ServiceSummary[]
}

export type Service = ServiceSummary & {
  reviews?: Review[]
  description: string
  seller: { userId: string; displayName: string }
}

export type SavedService = ServiceSummary & { isAvailable: boolean }
type SavedListingSummary = Pick<
  SavedService,
  'id' | 'title' | 'category' | 'minimumPrice' | 'maximumPrice' | 'isAvailable'
>

export function useSellerProfile(userId: string) {
  return useQuery({
    queryKey: ['sellers', userId],
    queryFn: () =>
      apiGet<SellerProfile>(`/sellers/${encodeURIComponent(userId)}`),
  })
}

export function useService(id: number) {
  return useQuery({
    queryKey: ['services', id],
    queryFn: () => apiGet<Service>(`/services/${id}`),
  })
}

export function useServices({ search = '' }: { search?: string } = {}) {
  const input = search.trim()
  const [term, setTerm] = useState(input)
  useEffect(() => {
    const timer = window.setTimeout(() => setTerm(input), 300)
    return () => window.clearTimeout(timer)
  }, [input])

  return useQuery({
    queryKey: ['services', 'list', term],
    queryFn: () =>
      apiGet<ServiceSummary[]>(
        `/services${term ? `?q=${encodeURIComponent(term)}` : ''}`,
      ),
    placeholderData: keepPreviousData,
  })
}

export function useSaved(serviceId: number, userId?: string) { //if a service is saved or not
  return useQuery({
    queryKey: ['me', 'saved-listings', userId],
    queryFn: () => apiGet<Array<{ id: number }>>('/me/saved-listings'),
    enabled: !!userId,
    select: (savedListings) =>
      savedListings.some((savedListing) => savedListing.id === serviceId)? true : false,
  }).data ?? false
}

function isNotFoundError(error: unknown): boolean {
  return (
    typeof error === 'object' &&
    error !== null &&
    'status' in error &&
    error.status === 404
  )
}

export function useSavedServices() {
  return useQuery({
    queryKey: ['me', 'saved-listings'],
    queryFn: async () => {
      const savedListings = await apiGet<SavedListingSummary[]>(
        '/me/saved-listings',
      )

      return Promise.all(
        savedListings.map(async (savedListing): Promise<SavedService> => {
          const summary: SavedService = {
            id: savedListing.id,
            title: savedListing.title,
            category: savedListing.category,
            createdAt: '', // Not needed for saved services, but required by the type
            minimumPrice: savedListing.minimumPrice,
            maximumPrice: savedListing.maximumPrice,
            coverImageUrl: null,
            averageRating: null,
            reviewCount: 0,
            isAvailable: savedListing.isAvailable,
          }

          if (!savedListing.isAvailable) {
            return summary
          }

          try {
            const service = await apiGet<Service>(
              `/services/${savedListing.id}`,
            )
            return { ...service, isAvailable: true }
          } catch (error) {
            if (isNotFoundError(error)) {
              return { ...summary, isAvailable: false }
            }

            throw error
          }
        }),
      )
    },
  })
}

export function useToggleSavedListing(serviceId: number) {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: async (isCurrentlySaved: boolean) => {
      if (isCurrentlySaved) {
        return apiDelete(`/me/saved-listings/${serviceId}`)
      }

      return apiPost(`/me/saved-listings/${serviceId}`)
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['me', 'saved-listings'] })
    },
  })
}
