import {
  useInfiniteQuery,
  useMutation,
  useQuery,
  useQueryClient,
} from '@tanstack/react-query'
import { apiGet, apiPost } from '../../api/client'
import { useRealtime } from './RealtimeContext'
import {
  mergeMessages,
  type ChatMessage,
  type Conversation,
  type MessagePage,
} from './chatTypes'

export function useConversations(userId?: string) {
  return useQuery({
    queryKey: ['chat', userId, 'conversations'],
    queryFn: () => apiGet<Conversation[]>('/conversations'),
    enabled: !!userId,
  })
}

export function useChat(userId: string, requestedId?: string) {
  const queryClient = useQueryClient()
  const realtime = useRealtime()
  const conversations = useConversations(userId)
  const activeId = requestedId ?? conversations.data?.[0]?.id
  const history = useInfiniteQuery({
    queryKey: ['chat', userId, 'messages', activeId],
    initialPageParam: null as string | null,
    queryFn: ({ pageParam }) =>
      apiGet<MessagePage>(
        `/conversations/${activeId}/messages?limit=30${pageParam ? `&before=${pageParam}` : ''}`,
      ),
    getNextPageParam: (page) => page.nextBefore ?? undefined,
    enabled: !!activeId,
    retry: false,
  })
  const live = useQuery<ChatMessage[]>({
    queryKey: ['chat', userId, 'live', activeId],
    queryFn: async () => [],
    initialData: [],
    enabled: false,
  })
  const read = useMutation({
    mutationFn: (throughMessageId: string) =>
      apiPost(`/conversations/${activeId}/read`, { throughMessageId }),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: ['chat', userId, 'conversations'],
      })
      void queryClient.invalidateQueries({
        queryKey: ['notifications', userId],
      })
    },
  })

  return {
    conversations,
    history,
    messages: mergeMessages(
      history.data?.pages.flatMap((page) => page.items) ?? [],
      live.data,
    ),
    activeId,
    activeConversation: conversations.data?.find((c) => c.id === activeId),
    isConnected: realtime.isConnected,
    connectionError: realtime.connectionError,
    reconnect: realtime.reconnect,
    setActiveConversation: realtime.setActiveConversation,
    sendMessage: (content: string) => {
      if (!activeId) throw new Error('Select a conversation.')
      return realtime.sendMessage(activeId, content)
    },
    read,
  }
}
