import { useQuery } from '@tanstack/react-query'
import { apiGet } from '../../api/client'
import { useCurrentUser } from '../auth/useCurrentUser'

type OrderDetail = {
  order: {
    id: number
    serviceId: number
    serviceTitle: string
    buyerId: string
    sellerId: string
    buyerName: string
    sellerName: string
    status: string
    finalPrice: number | null
  }
  requirements: string
  deliveryDate: string | null
}

export function useOrder(orderId: string | undefined) {
  const { data: user } = useCurrentUser()
  return useQuery({
    queryKey: ['orders', user?.id, orderId],
    queryFn: () => apiGet<OrderDetail>(`/me/orders/${orderId}`),
    enabled: !!user?.id && !!orderId,
    retry: false,
  })
}
