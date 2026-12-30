import {
  HubConnectionBuilder,
  HubConnectionState,
  type HubConnection,
} from '@microsoft/signalr'
import { useQueryClient, type InfiniteData } from '@tanstack/react-query'
import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react'
import { baseUrl, getToken } from '../../api/client'
import { RealtimeContext } from './RealtimeContext'
import {
  mergeMessages,
  type ChatMessage,
  type MessagePage,
  type MessagesRead,
} from './chatTypes'

export function RealtimeProvider({
  userId,
  children,
}: {
  userId?: string
  children: ReactNode
}) {
  const queryClient = useQueryClient()
  const connectionRef = useRef<HubConnection | null>(null)
  const activeConversation = useRef<string | null>(null)
  const [isConnected, setIsConnected] = useState(false)
  const [connectionError, setConnectionError] = useState<string | null>(null)
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    if (!userId) return
    let disposed = false
    let retryTimer: ReturnType<typeof setTimeout> | undefined
    const connection = new HubConnectionBuilder()
      .withUrl(`${baseUrl}/hubs/chat`, {
        accessTokenFactory: async () => (await getToken()) ?? '',
      })
      .withAutomaticReconnect()
      .build()
    connectionRef.current = connection

    function refreshConversations() {
      void queryClient.invalidateQueries({
        queryKey: ['chat', userId, 'conversations'],
      })
    }
    function refreshNotifications() {
      void queryClient.invalidateQueries({
        queryKey: ['notifications', userId],
      })
      refreshConversations()
    }
    function refreshOrders() {
      void queryClient.invalidateQueries({ queryKey: ['requests'] })
      void queryClient.invalidateQueries({ queryKey: ['orders', userId] })
      void queryClient.invalidateQueries({ queryKey: ['seller-requests', userId] })
    }

    const refresh = () => {
      if (disposed) return
      setIsConnected(true)
      setConnectionError(null)
      void connection
        .invoke('SetActiveConversation', activeConversation.current)
        .catch(() => undefined)
      // Start again from the newest page; a disconnect may span more than one page.
      void queryClient.resetQueries({ queryKey: ['chat', userId, 'live'] })
      void queryClient.resetQueries({ queryKey: ['chat', userId, 'messages'] })
      refreshNotifications()
      refreshOrders()
    }
    connection.on('ReceiveMessage', (message: ChatMessage) => {
      if (disposed) return
      queryClient.setQueryData<ChatMessage[]>(
        ['chat', userId, 'live', message.conversationId],
        (previous = []) => mergeMessages(previous, [message]),
      )
      refreshConversations()
    })
    connection.on('MessagesRead', (receipt: MessagesRead) => {
      if (disposed) return
      const ids = new Set(receipt.messageIds)
      const markRead = (messages: ChatMessage[]) =>
        messages.map((message) =>
          ids.has(message.id)
            ? { ...message, readAt: receipt.readAt }
            : message,
        )
      queryClient.setQueryData<ChatMessage[]>(
        ['chat', userId, 'live', receipt.conversationId],
        (messages) => messages && markRead(messages),
      )
      queryClient.setQueryData<InfiniteData<MessagePage>>(
        ['chat', userId, 'messages', receipt.conversationId],
        (history) =>
          history && {
            ...history,
            pages: history.pages.map((page) => ({
              ...page,
              items: markRead(page.items),
            })),
          },
      )
      void queryClient.invalidateQueries({
        queryKey: ['chat', userId, 'messages', receipt.conversationId],
      })
    })
    connection.on('ReceiveNotification', () => {
      if (disposed) return
      refreshNotifications()
      refreshOrders()
    })
    connection.on('NotificationsRead', () => {
      if (disposed) return
      refreshNotifications()
    })
    connection.onreconnecting(() => {
      if (!disposed) setIsConnected(false)
    })
    connection.onreconnected(refresh)

    async function start() {
      try {
        await connection.start()
        refresh()
      } catch {
        if (disposed) return
        setIsConnected(false)
        setConnectionError('Could not connect. Retrying automatically.')
        retryTimer = setTimeout(() => void start(), 10000)
      }
    }
    connection.onclose(() => {
      if (disposed) return
      setIsConnected(false)
      setConnectionError('Connection lost. Retrying automatically.')
      retryTimer = setTimeout(() => void start(), 10000)
    })
    void start()
    return () => {
      disposed = true
      clearTimeout(retryTimer)
      connectionRef.current = null
      void connection.stop()
    }
  }, [userId, queryClient, attempt])

  const setActiveConversation = useCallback((conversationId: string | null) => {
    if (activeConversation.current === conversationId) return
    activeConversation.current = conversationId
    const connection = connectionRef.current
    if (connection?.state === HubConnectionState.Connected) {
      void connection
        .invoke('SetActiveConversation', conversationId)
        .catch(() => undefined)
    }
  }, [])

  async function sendMessage(conversationId: string, content: string) {
    const connection = connectionRef.current
    if (connection?.state !== HubConnectionState.Connected) {
      throw new Error('Chat is disconnected. Please reconnect and try again.')
    }
    const message = await connection.invoke<ChatMessage>(
      'SendMessage',
      conversationId,
      content,
    )
    queryClient.setQueryData<ChatMessage[]>(
      ['chat', userId, 'live', conversationId],
      (previous = []) => mergeMessages(previous, [message]),
    )
    return message
  }

  return (
    <RealtimeContext.Provider
      value={{
        isConnected: !!userId && isConnected,
        connectionError,
        reconnect: () => setAttempt((value) => value + 1),
        sendMessage,
        setActiveConversation,
      }}
    >
      {children}
    </RealtimeContext.Provider>
  )
}
