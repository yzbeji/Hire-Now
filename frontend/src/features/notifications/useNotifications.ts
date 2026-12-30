import {
  useInfiniteQuery,
  useMutation,
  useQuery,
  useQueryClient,
} from '@tanstack/react-query'
import { apiGet, apiPost } from '../../api/client'

export type Notification = {
  id: number
  type: string
  title: string
  body: string
  link: string
  conversationId: string | null
  orderId: number | null
  createdAt: string
  readAt: string | null
}

export function useNotifications(userId: string, isOpen: boolean) {
  const queryClient = useQueryClient()
  const count = useQuery({
    queryKey: ['notifications', userId, 'count'],
    queryFn: () => apiGet<{ count: number }>('/notifications/unread-count'),
  })
  const notifications = useInfiniteQuery({
    queryKey: ['notifications', userId, 'list'],
    initialPageParam: null as number | null,
    queryFn: ({ pageParam }) =>
      apiGet<Notification[]>(
        `/notifications?limit=30${pageParam ? `&before=${pageParam}` : ''}`,
      ),
    getNextPageParam: (page) =>
      page.length === 30 ? page.at(-1)?.id : undefined,
    enabled: isOpen,
  })
  const refresh = () =>
    queryClient.invalidateQueries({ queryKey: ['notifications', userId] })
  const markRead = useMutation({
    mutationFn: (id: number) => apiPost(`/notifications/${id}/read`),
    onSuccess: refresh,
  })
  const markAllRead = useMutation({
    mutationFn: (throughId: number) =>
      apiPost('/notifications/read-all', { throughId }),
    onSuccess: refresh,
  })

  return {
    count,
    notifications,
    items: notifications.data?.pages.flat() ?? [],
    unreadCount: count.data?.count ?? 0,
    markRead,
    markAllRead,
  }
}
