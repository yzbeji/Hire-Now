import {
  Alert,
  Badge,
  Box,
  Button,
  CircularProgress,
  List,
  ListItemButton,
  ListItemText,
  Paper,
  Stack,
  TextField,
  Typography,
} from '@mui/material'
import { useMutation } from '@tanstack/react-query'
import { useEffect, useRef, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { keycloak } from '../auth/keycloak'
import { useAuth } from '../auth/useAuth'
import { useCurrentUser } from '../auth/useCurrentUser'
import { useChat } from './useChat'

export function Chat() {
  const { isReady, isAuthenticated } = useAuth()
  const currentUser = useCurrentUser()

  if (!isReady || (isAuthenticated && currentUser.isPending)) {
    return <CircularProgress aria-label="Loading chat" />
  }
  if (!isAuthenticated) {
    return (
      <Stack spacing={2} sx={{ alignItems: 'flex-start' }}>
        <Typography>Sign in to open your conversations.</Typography>
        <Button variant="contained" onClick={() => keycloak.login()}>
          Sign in
        </Button>
      </Stack>
    )
  }
  if (!currentUser.data) {
    return <Alert severity="error">Could not load your account.</Alert>
  }
  return <ChatView key={currentUser.data.id} userId={currentUser.data.id} />
}

function ChatView({ userId }: { userId: string }) {
  const { conversationId } = useParams()
  const navigate = useNavigate()
  const chat = useChat(userId, conversationId)

  useEffect(() => {
    // Keep the selected thread stable when a different conversation moves to the top.
    if (!conversationId && chat.activeId)
      void navigate(`/chat/${chat.activeId}`, { replace: true })
  }, [conversationId, chat.activeId, navigate])

  return (
    <Stack spacing={2}>
      <Typography variant="h2" component="h1">
        Chat
      </Typography>
      {chat.connectionError ? (
        <Alert
          severity="error"
          action={
            <Button color="inherit" onClick={chat.reconnect}>
              Reconnect
            </Button>
          }
        >
          {chat.connectionError}
        </Alert>
      ) : (
        !chat.isConnected && (
          <Alert severity="info">Connecting to chat...</Alert>
        )
      )}
      <Stack direction={{ xs: 'column', md: 'row' }} spacing={2}>
        <Paper sx={{ width: { xs: '100%', md: 280 }, flexShrink: 0, p: 2 }}>
          <Typography variant="h3" component="h2">
            Conversations
          </Typography>
          {chat.conversations.isPending && (
            <CircularProgress aria-label="Loading conversations" />
          )}
          {chat.conversations.isError && (
            <Alert severity="error">Could not load conversations.</Alert>
          )}
          {chat.conversations.data?.length === 0 && (
            <Typography sx={{ mt: 2 }}>No conversations yet.</Typography>
          )}
          <List aria-label="Conversations">
            {chat.conversations.data?.map((conversation) => (
              <ListItemButton
                key={conversation.id}
                component={Link}
                to={`/chat/${conversation.id}`}
                selected={conversation.id === chat.activeId}
              >
                <ListItemText
                  primary={conversation.participantName}
                  secondary={conversation.lastMessage ?? 'No messages yet.'}
                  slotProps={{ secondary: { noWrap: true } }}
                />
                <Badge
                  color="primary"
                  badgeContent={conversation.unreadCount}
                  aria-label={`${conversation.unreadCount} unread messages`}
                  sx={{ ml: 2, mr: 1 }}
                />
              </ListItemButton>
            ))}
          </List>
        </Paper>
        <Paper sx={{ flex: 1, minWidth: 0, p: 2 }}>
          {chat.activeId ? (
            <MessageThread key={chat.activeId} userId={userId} chat={chat} />
          ) : (
            <Typography>Select a conversation to start chatting.</Typography>
          )}
        </Paper>
      </Stack>
    </Stack>
  )
}

function MessageThread({
  userId,
  chat,
}: {
  userId: string
  chat: ReturnType<typeof useChat>
}) {
  const { activeId, messages, history, read, setActiveConversation } = chat
  const send = useMutation({ mutationFn: chat.sendMessage })
  const { mutateAsync: markRead } = read
  const isLoading = history.isPending
  const isError = history.isLoadingError
  const participantName =
    chat.activeConversation?.participantName ?? 'Conversation'
  const canSend =
    chat.isConnected && !!chat.activeConversation && !!history.data
  const [content, setContent] = useState('')
  const end = useRef<HTMLDivElement>(null)
  const thread = useRef<HTMLDivElement>(null)
  const atBottom = useRef(true)
  const lastRead = useRef<string | null>(null)
  const latestId = messages.at(-1)?.id

  useEffect(() => {
    if (atBottom.current) end.current?.scrollIntoView({ block: 'nearest' })
  }, [latestId])

  useEffect(() => {
    return () => setActiveConversation(null)
  }, [setActiveConversation])

  useEffect(() => {
    function updateReadState() {
      const element = thread.current
      if (element)
        atBottom.current =
          element.scrollHeight - element.scrollTop - element.clientHeight < 48
      const isViewed =
        !isLoading &&
        !isError &&
        document.visibilityState === 'visible' &&
        atBottom.current
      setActiveConversation(isViewed ? (activeId ?? null) : null)
      if (!latestId || !isViewed || lastRead.current === latestId) return
      lastRead.current = latestId
      void markRead(latestId).catch(() => {
        // The mutation exposes a retry action without interrupting the conversation.
        if (lastRead.current === latestId) lastRead.current = null
      })
    }
    updateReadState()
    document.addEventListener('visibilitychange', updateReadState)
    window.addEventListener('focus', updateReadState)
    const element = thread.current
    element?.addEventListener('scroll', updateReadState)
    return () => {
      document.removeEventListener('visibilitychange', updateReadState)
      window.removeEventListener('focus', updateReadState)
      element?.removeEventListener('scroll', updateReadState)
    }
  }, [activeId, latestId, isLoading, isError, markRead, setActiveConversation])

  async function loadOlder() {
    const element = thread.current
    const previousHeight = element?.scrollHeight ?? 0
    const previousTop = element?.scrollTop ?? 0
    await history.fetchNextPage()
    requestAnimationFrame(() => {
      if (element)
        element.scrollTop = previousTop + element.scrollHeight - previousHeight
    })
  }

  return (
    <Stack spacing={2}>
      <Typography variant="h3" component="h2">
        {participantName}
      </Typography>
      {isLoading && <CircularProgress aria-label="Loading messages" />}
      {isError && (
        <Alert severity="error">Could not load this conversation.</Alert>
      )}
      <Box
        ref={thread}
        role="log"
        aria-label="Messages"
        aria-live="polite"
        sx={{ height: 360, overflowY: 'auto' }}
      >
        {history.hasNextPage && (
          <Button
            onClick={() => void loadOlder()}
            disabled={history.isFetchingNextPage}
          >
            {history.isFetchingNextPage
              ? 'Loading older messages…'
              : 'Load older messages'}
          </Button>
        )}
        {history.isFetchNextPageError && (
          <Alert severity="error">
            Could not load older messages. Please try again.
          </Alert>
        )}
        {!isLoading && !isError && messages.length === 0 && (
          <Typography>No messages yet.</Typography>
        )}
        <Stack spacing={2}>
          {messages.map((message) => (
            <Box
              key={message.id}
              sx={{
                alignSelf:
                  message.senderId === userId ? 'flex-end' : 'flex-start',
                maxWidth: '85%',
                p: 1.5,
                bgcolor: 'action.hover',
                borderRadius: 1,
              }}
            >
              <Typography variant="caption" component="p">
                {message.senderId === userId ? 'You' : participantName}
                {' · '}
                <time dateTime={message.sentAt}>
                  {new Date(message.sentAt).toLocaleString()}
                </time>
              </Typography>
              <Typography
                sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}
              >
                {message.content}
              </Typography>
              {message.senderId === userId && (
                <Typography variant="caption" component="p">
                  {message.readAt ? 'Seen' : 'Sent'}
                </Typography>
              )}
            </Box>
          ))}
          <div ref={end} />
        </Stack>
      </Box>
      {read.isError && (
        <Alert
          severity="warning"
          action={
            <Button
              onClick={() => {
                if (latestId) void markRead(latestId).catch(() => undefined)
              }}
            >
              Retry
            </Button>
          }
        >
          Could not update your unread messages.
        </Alert>
      )}
      {send.isError && (
        <Alert severity="error">
          Could not send your message. Please try again.
        </Alert>
      )}
      <Stack
        component="form"
        spacing={1}
        onSubmit={(event) => {
          event.preventDefault()
          if (content.trim() && canSend && !send.isPending)
            send.mutate(content.trim(), { onSuccess: () => setContent('') })
        }}
      >
        <TextField
          label="Message"
          multiline
          minRows={2}
          value={content}
          onChange={(event) => setContent(event.target.value)}
          slotProps={{ htmlInput: { maxLength: 2000 } }}
          disabled={!canSend || send.isPending}
          fullWidth
        />
        <Button
          type="submit"
          variant="contained"
          disabled={!canSend || send.isPending || !content.trim()}
        >
          {send.isPending ? 'Sending...' : 'Send'}
        </Button>
      </Stack>
    </Stack>
  )
}
