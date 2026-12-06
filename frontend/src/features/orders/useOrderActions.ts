import { useMutation, useQueryClient } from '@tanstack/react-query'
import { apiDownload, apiPost, apiPostForm } from '../../api/client'

export const maxProofBytes = 20 * 1024 * 1024

export function formatSize(bytes: number) {
  if (bytes < 1024) return `${bytes} B`
  if (bytes < 1024 * 1024) return `${Math.round(bytes / 1024)} KB`
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`
}

export type DeliveryValues = {
  message: string
  link: string
  file: File | null
}

function useRefreshOrders() {
  const queryClient = useQueryClient()
  return () => {
    queryClient.invalidateQueries({ queryKey: ['orders'] })
    queryClient.invalidateQueries({ queryKey: ['requests'] })
    queryClient.invalidateQueries({ queryKey: ['seller-requests'] })
  }
}

/** Opens Stripe Checkout for an accepted order. Stripe sends the buyer back to the order page. */
export function usePayOrder(orderId: number) {
  return useMutation({
    mutationFn: () =>
      apiPost<{ url: string }>(`/me/orders/${orderId}/checkout`),
    onSuccess: ({ url }) => window.location.assign(url),
  })
}

export function useDeliverOrder(orderId: number) {
  const refresh = useRefreshOrders()
  return useMutation({
    mutationFn: ({ message, link, file }: DeliveryValues) => {
      const form = new FormData()
      form.append('message', message.trim())
      if (link.trim()) form.append('link', link.trim())
      if (file) form.append('file', file)
      return apiPostForm(`/seller/orders/${orderId}/deliver`, form)
    },
    onSuccess: refresh,
  })
}

export function useApproveOrder(orderId: number) {
  const refresh = useRefreshOrders()
  return useMutation({
    mutationFn: () => apiPost(`/me/orders/${orderId}/approve`),
    onSuccess: refresh,
  })
}

export function useDownloadProof(orderId: number) {
  return useMutation({
    mutationFn: (fileName: string) =>
      apiDownload(`/me/orders/${orderId}/delivery/file`, fileName),
  })
}
