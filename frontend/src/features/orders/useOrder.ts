import { useQuery } from '@tanstack/react-query'
import { apiGet } from '../../api/client'
import { useCurrentUser } from '../auth/useCurrentUser'

/** Where the buyer's money is: held by HireNow, waiting to reach the seller, or sent to them. */
export type Payment = 'Held' | 'PayoutPending' | 'Released'

export type Delivery = {
  message: string
  link: string | null
  fileName: string | null
  fileSize: number | null
  deliveredAt: string
  autoCompleteAt: string
}

export type OrderDetail = {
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
  payment: Payment | null
  delivery: Delivery | null
}

/**
 * With waitForPayment, checks every few seconds while the order is still Accepted:
 * the buyer can return from Stripe before Stripe's webhook has marked it Paid.
 */
export function useOrder(
  orderId: string | undefined,
  { waitForPayment = false } = {},
) {
  const { data: user } = useCurrentUser()
  return useQuery({
    queryKey: ['orders', user?.id, orderId],
    queryFn: () => apiGet<OrderDetail>(`/me/orders/${orderId}`),
    enabled: !!user?.id && !!orderId,
    retry: false,
    refetchInterval: (query) =>
      waitForPayment &&
      query.state.data?.order.status === 'Accepted' &&
      query.state.dataUpdateCount < 20
        ? 2000
        : false,
  })
}
