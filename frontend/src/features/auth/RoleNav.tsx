import { Badge, Button, Stack } from '@mui/material'
import { NavLink } from 'react-router'
import { useRequestCount } from '../orders/useOrders'
import { useCurrentUser, type Role } from './useCurrentUser'
import { useConversations } from '../chat/useChat'

const links: { to: string; label: string; role: Role }[] = [
  { to: '/seller', label: 'Seller area', role: 'Seller' },
  { to: '/buyer', label: 'Buyer area', role: 'Buyer' },
  { to: '/admin', label: 'Admin area', role: 'Admin' },
]

const activeSx = {
  '&.active': { textDecoration: 'underline', textUnderlineOffset: 6 },
}

export function RoleNav() {
  const { data: user } = useCurrentUser()
  const isSeller = user?.roles.includes('Seller') ?? false
  const requestCount = useRequestCount(isSeller)
  const conversations = useConversations(user?.id)
  const unreadCount =
    conversations.data?.reduce(
      (total, conversation) => total + conversation.unreadCount,
      0,
    ) ?? 0

  return (
    <Stack component="nav" aria-label="Main" direction="row" spacing={1}>
      <Button
        component={NavLink}
        to="/services"
        end
        color="inherit"
        sx={activeSx}
      >
        Browse services
      </Button>
      {links
        .filter(({ role }) => user?.roles.includes(role))
        .map(({ to, label }) => (
          <Button
            key={to}
            component={NavLink}
            to={to}
            color="inherit"
            sx={activeSx}
          >
            {label}
          </Button>
        ))}
      {isSeller && (
        <Button
          component={NavLink}
          to="/seller/requests"
          color="inherit"
          sx={activeSx}
        >
          <Badge
            badgeContent={requestCount.data?.count ?? 0}
            color="error"
            sx={{ '& .MuiBadge-badge': { right: -14 } }}
          >
            Requests
          </Badge>
        </Button>
      )}
      {user && (
        <Button component={NavLink} to="/orders" color="inherit" sx={activeSx}>
          My orders
        </Button>
      )}
      {user && (
        <Button
          component={NavLink}
          to="/chat"
          color="inherit"
          aria-label={`Chat, ${unreadCount} unread messages`}
        >
          <Badge badgeContent={unreadCount} color="error">
            Chat
          </Badge>
        </Button>
      )}
    </Stack>
  )
}
