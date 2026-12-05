import { Alert, Button, CircularProgress, Typography } from '@mui/material'
import { Link } from 'react-router'
import { useCurrentUser } from '../auth/useCurrentUser'
import { ChatButton } from '../chat/ChatButton'
import { useConversations } from '../chat/useChat'

export function OrderChatButton({
  buyerId,
  sellerId,
}: {
  buyerId: string
  sellerId: string
}) {
  const { data: user } = useCurrentUser()
  const conversations = useConversations(user?.id)
  if (conversations.isPending)
    return <CircularProgress aria-label="Loading conversation" />
  if (conversations.isError)
    return <Alert severity="error">Could not load the conversation.</Alert>
  const conversation = conversations.data?.find(
    (item) => item.buyerId === buyerId && item.sellerId === sellerId,
  )
  if (conversation)
    return (
      <Button component={Link} to={`/chat/${conversation.id}`}>
        Open conversation
      </Button>
    )
  if (user?.id === buyerId) return <ChatButton sellerId={sellerId} />
  return (
    <Typography color="text.secondary">
      The buyer has not started a conversation yet.
    </Typography>
  )
}
