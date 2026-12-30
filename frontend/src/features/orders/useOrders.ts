import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiGet, apiPost } from '../../api/client'
import { useCurrentUser } from '../auth/useCurrentUser'
import { useOrder, type Payment, type Delivery } from './useOrder'

export type OrderStatus =
    | 'Requested'
    | 'Accepted'
    | 'Paid'
    | 'Delivered'
    | 'Completed'
    | 'Declined'
    | 'Cancelled'

export const orderStatuses: OrderStatus[] = [
    'Requested',
    'Accepted',
    'Paid',
    'Delivered',
    'Completed',
    'Declined',
    'Cancelled',
]

export type OrderGroup = 'active' | 'completed' | 'cancelled'

export type NextAction =
    | 'AcceptOrDecline'
    | 'Withdraw'
    | 'PayNow'
    | 'Deliver'
    | 'ApproveDelivery'
    | 'LeaveReview'

export type SellerRequest = {
    id: number
    serviceId: number
    serviceTitle: string
    buyerId: string
    buyerName: string
    buyerRating?: number | null
    message: string
    budget: number | null
    preferredDate: string | null
    status: OrderStatus
    createdAt: string
    finalPrice: number | null
    deliveryDate: string | null
    declineReason: string | null
    minimumPrice: number
    maximumPrice: number
}

export type OrderSummary = {
    id: number
    serviceId: number
    serviceTitle: string
    buyerId: string
    buyerName: string
    sellerId: string
    sellerName: string
    finalPrice: number | null
    createdAt: string
    status: OrderStatus
}

export type TimelineEntry = {
    status: OrderStatus
    changedAt: string
    changedBy: string
    changedByName: string
}

export type OrderReview = {
    stars: number | null
    comment: string | null
    canCreate: boolean
    canEdit: boolean
}

export type OrderDetailData = {
    review?: OrderReview | null
    order: OrderSummary
    requirements: string
    desiredDeadline: string | null
    deliveryDate: string | null
    declineReason: string | null
    nextAction: NextAction | null
    canWithdraw: boolean
    canCancel?: boolean
    cancelDeadline?: string | null
    viewerRole: 'Buyer' | 'Seller'
    timeline: TimelineEntry[]
    payment: Payment | null
    delivery: Delivery | null
}

type Problem = { errors?: Record<string, string[]>; detail?: string }

export function problemOf(error: unknown) {
    const e = error as { status?: number; payload?: Problem } | null | undefined
    return {
    status: e?.status,
    errors: e?.payload?.errors ?? {},
    detail: e?.payload?.detail,
    }
}

export function useSellerRequests(status?: OrderStatus) {
    const { data: user } = useCurrentUser()
    return useQuery<SellerRequest[]>({
    queryKey: ['seller-requests', user?.id, 'list', status ?? 'all'],
    enabled: !!user?.id,
    queryFn: () =>
        apiGet<SellerRequest[]>(
        `/seller/requests${status ? `?status=${status}` : ''}`,
        ),
    })
}

export function useRequestCount(enabled: boolean) {
    const { data: user } = useCurrentUser()
    return useQuery<{ count: number }>({
    queryKey: ['seller-requests', user?.id, 'count'],
    queryFn: () => apiGet<{ count: number }>('/seller/requests/count'),
    enabled: enabled && !!user?.id,
    refetchInterval: 30_000,
    })
}

export function useOrderHistory(group?: OrderGroup) {
    const { data: user } = useCurrentUser()
    return useQuery<OrderSummary[]>({
    queryKey: ['orders', user?.id, 'list', group ?? 'all'],
    enabled: !!user?.id,
    queryFn: () =>
        apiGet<OrderSummary[]>(`/me/orders${group ? `?filter=${group}` : ''}`),
    })
}

export function useOrderDetail(orderId: number) {
    return useOrder(String(orderId))
}

function useInvalidateOrders() {
    const queryClient = useQueryClient()
    return () =>
    Promise.all([
        queryClient.invalidateQueries({ queryKey: ['seller-requests'] }),
        queryClient.invalidateQueries({ queryKey: ['orders'] }),
        queryClient.invalidateQueries({ queryKey: ['requests'] }),
    ])
}

export function useAcceptOrder() {
    const invalidate = useInvalidateOrders()
    return useMutation({
    mutationFn: (v: { id: number; finalPrice: number; deliveryDate: string }) =>
        apiPost<SellerRequest>(`/seller/requests/${v.id}/accept`, {
        finalPrice: v.finalPrice,
        deliveryDate: v.deliveryDate,
        }),
    onSettled: invalidate,
    })
}

export function useDeclineOrder() {
    const invalidate = useInvalidateOrders()
    return useMutation({
    mutationFn: (v: { id: number; reason?: string }) =>
        apiPost<SellerRequest>(`/seller/requests/${v.id}/decline`, {
        reason: v.reason,
        }),
    onSettled: invalidate,
    })
}

export function useCancelOrder() {
    const invalidate = useInvalidateOrders()
    return useMutation({
    mutationFn: (id: number) => apiPost(`/me/orders/${id}/cancel`),
    onSettled: invalidate,
    })
}
