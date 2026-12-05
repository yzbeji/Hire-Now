export type Conversation = {
  id: string
  buyerId: string
  sellerId: string
  participantName: string
  lastMessage: string | null
  unreadCount: number
}

export type ChatMessage = {
  id: string
  conversationId: string
  senderId: string
  content: string
  sentAt: string
  readAt: string | null
}

export type MessagePage = { items: ChatMessage[]; nextBefore: string | null }

export type MessagesRead = {
  conversationId: string
  messageIds: string[]
  readAt: string
}

function timestamp(value: string) {
  // The API returns UTC with up to seven fractional digits; Date truncates these to milliseconds.
  const [seconds, fraction = ''] = value.replace(/Z$/, '').split('.')
  return `${seconds}.${fraction.padEnd(7, '0')}`
}

export function mergeMessages(history: ChatMessage[], live: ChatMessage[]) {
  const messages = new Map<string, ChatMessage>()
  for (const message of [...history, ...live]) {
    const previous = messages.get(message.id)
    messages.set(message.id, {
      ...message,
      readAt: message.readAt ?? previous?.readAt ?? null,
    })
  }
  return [...messages.values()].sort(
    (a, b) =>
      timestamp(a.sentAt).localeCompare(timestamp(b.sentAt)) ||
      a.id.localeCompare(b.id),
  )
}
