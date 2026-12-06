import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiGet, apiPost } from '../../api/client'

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
    changedByName: string
}

export type OrderDetailData = {
    order: OrderSummary
    requirements: string
    desiredDeadline: string | null
    deliveryDate: string | null
    declineReason: string | null
    nextAction: NextAction | null
    canWithdraw: boolean
    canCancel: boolean
    cancelDeadline: string | null
    viewerRole: 'Buyer' | 'Seller'
    timeline: TimelineEntry[]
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
    return useQuery<SellerRequest[]>({
    queryKey: ['seller-requests', 'list', status ?? 'all'],
    queryFn: () =>
        apiGet<SellerRequest[]>(
        `/seller/requests${status ? `?status=${status}` : ''}`,
        ),
    })
}

export function useRequestCount(enabled: boolean) {
    return useQuery<{ count: number }>({
    queryKey: ['seller-requests', 'count'],
    queryFn: () => apiGet<{ count: number }>('/seller/requests/count'),
    enabled,
    refetchInterval: 30_000,
    })
}

export function useOrderHistory(group?: OrderGroup) {
    return useQuery<OrderSummary[]>({
    queryKey: ['orders', 'list', group ?? 'all'],
    queryFn: () =>
        apiGet<OrderSummary[]>(`/me/orders${group ? `?filter=${group}` : ''}`),
    })
}

export function useOrderDetail(orderId: number) {
    return useQuery<OrderDetailData>({
    queryKey: ['orders', 'detail', orderId],
    queryFn: () => apiGet<OrderDetailData>(`/me/orders/${orderId}`),
    enabled: Number.isFinite(orderId),
    retry: false,
    })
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