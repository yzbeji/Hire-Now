import { createContext, useContext } from 'react'
import type { ChatMessage } from './chatTypes'

export const RealtimeContext = createContext<{
  isConnected: boolean
  connectionError: string | null
  reconnect: () => void
  sendMessage: (conversationId: string, content: string) => Promise<ChatMessage>
  setActiveConversation: (conversationId: string | null) => void
} | null>(null)

export function useRealtime() {
  const context = useContext(RealtimeContext)
  if (!context) throw new Error('RealtimeProvider is missing.')
  return context
}
