import NotificationsOutlined from '@mui/icons-material/NotificationsOutlined'
import {
  Alert,
  Badge,
  Box,
  Button,
  CircularProgress,
  IconButton,
  List,
  ListItem,
  ListItemButton,
  ListItemText,
  Popover,
  Stack,
  Typography,
} from '@mui/material'
import { useState } from 'react'
import { Link } from 'react-router'
import { useNotifications } from './useNotifications'

export function NotificationBell({ userId }: { userId: string }) {
  const [anchor, setAnchor] = useState<HTMLButtonElement | null>(null)
  const { count, notifications, items, unreadCount, markRead, markAllRead } =
    useNotifications(userId, !!anchor)
  const isPending = markRead.isPending || markAllRead.isPending

  return (
    <>
      <IconButton
        color="inherit"
        aria-label={`Notifications, ${unreadCount} unread`}
        aria-haspopup="dialog"
        aria-expanded={!!anchor}
        aria-controls={anchor ? 'notifications-panel' : undefined}
        onClick={(event) => setAnchor(event.currentTarget)}
      >
        <Badge badgeContent={unreadCount} color="error">
          <NotificationsOutlined />
        </Badge>
      </IconButton>
      <Popover
        open={!!anchor}
        anchorEl={anchor}
        onClose={() => setAnchor(null)}
        anchorOrigin={{ vertical: 'bottom', horizontal: 'right' }}
        transformOrigin={{ vertical: 'top', horizontal: 'right' }}
      >
        <Box
          id="notifications-panel"
          role="dialog"
          aria-label="Notifications"
          sx={{
            width: { xs: 300, sm: 400 },
            maxHeight: '70vh',
            overflowY: 'auto',
            p: 2,
          }}
        >
          <Stack
            direction="row"
            sx={{ justifyContent: 'space-between', alignItems: 'center' }}
          >
            <Typography variant="h3" component="h2">
              Notifications
            </Typography>
            <Button
              disabled={!unreadCount || !items.length || isPending}
              onClick={() => markAllRead.mutate(items[0].id)}
            >
              Mark all read
            </Button>
          </Stack>
          {count.isError && (
            <Alert severity="error">Could not load the unread count.</Alert>
          )}
          {notifications.isPending && (
            <CircularProgress aria-label="Loading notifications" />
          )}
          {notifications.isError && (
            <Alert
              severity="error"
              action={
                <Button onClick={() => void notifications.refetch()}>
                  Retry
                </Button>
              }
            >
              Could not load notifications.
            </Alert>
          )}
          {(markRead.isError || markAllRead.isError) && (
            <Alert severity="error">
              Could not mark notifications as read. Please try again.
            </Alert>
          )}
          {notifications.isSuccess && items.length === 0 && (
            <Typography sx={{ mt: 2 }}>No notifications yet.</Typography>
          )}
          <List aria-label="Recent notifications">
            {items.map((notification) => (
              <ListItem
                key={notification.id}
                disablePadding
                sx={{ flexWrap: 'wrap' }}
              >
                <ListItemButton
                  component={Link}
                  to={notification.link}
                  sx={{
                    bgcolor: notification.readAt
                      ? undefined
                      : 'action.selected',
                  }}
                  onClick={() => {
                    if (!notification.readAt) markRead.mutate(notification.id)
                    setAnchor(null)
                  }}
                >
                  <ListItemText
                    primary={notification.title}
                    secondary={
                      <>
                        {notification.body}
                        <br />
                        <time dateTime={notification.createdAt}>
                          {new Date(notification.createdAt).toLocaleString()}
                        </time>
                      </>
                    }
                    slotProps={{
                      primary: {
                        fontWeight: notification.readAt ? 'normal' : 'bold',
                      },
                      secondary: { sx: { overflowWrap: 'anywhere' } },
                    }}
                  />
                </ListItemButton>
                {!notification.readAt && (
                  <Button
                    size="small"
                    disabled={isPending}
                    aria-label={`Mark ${notification.title.toLowerCase()} as read`}
                    onClick={() => markRead.mutate(notification.id)}
                  >
                    Mark read
                  </Button>
                )}
              </ListItem>
            ))}
          </List>
          {notifications.hasNextPage && (
            <Button
              disabled={notifications.isFetchingNextPage}
              onClick={() => void notifications.fetchNextPage()}
            >
              {notifications.isFetchingNextPage
                ? 'Loading…'
                : 'Load older notifications'}
            </Button>
          )}
        </Box>
      </Popover>
    </>
  )
}
