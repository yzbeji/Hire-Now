import {
  Alert,
  Button,
  Chip,
  CircularProgress,
  Paper,
  Stack,
  Typography,
} from '@mui/material'
import { Link, useParams } from 'react-router'
import { useAuth } from '../auth/useAuth'
import { keycloak } from '../auth/keycloak'
import { OrderChatButton } from './OrderChatButton'
import { useOrder } from './useOrder'

export function OrderDetail() {
  const { orderId } = useParams()
  const { isReady, isAuthenticated } = useAuth()
  const detail = useOrder(orderId)
  if (!isReady) return <CircularProgress aria-label="Loading order" />
  if (!isAuthenticated)
    return (
      <Stack spacing={2} sx={{ alignItems: 'flex-start' }}>
        <Typography>Sign in to view your order.</Typography>
        <Button variant="contained" onClick={() => keycloak.login()}>
          Sign in
        </Button>
      </Stack>
    )
  if (detail.isError)
    return <Alert severity="error">Could not load this order.</Alert>
  if (!detail.data) return <CircularProgress aria-label="Loading order" />
  const { order, requirements, deliveryDate } = detail.data
  return (
    <Paper sx={{ p: 3, maxWidth: 720 }}>
      <Stack spacing={2} sx={{ alignItems: 'flex-start' }}>
        <Typography variant="h2" component="h1">
          Order #{order.id}
        </Typography>
        <Typography variant="h3" component="h2">
          {order.serviceTitle}
        </Typography>
        <Chip label={order.status} variant="outlined" />
        <Typography>Service provider: {order.sellerName}</Typography>
        <Typography>Service seeker: {order.buyerName}</Typography>
        <Typography sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
          {requirements}
        </Typography>
        {order.finalPrice != null && (
          <Typography>Final price: {order.finalPrice}</Typography>
        )}
        {deliveryDate && <Typography>Delivery date: {deliveryDate}</Typography>}
        <OrderChatButton buyerId={order.buyerId} sellerId={order.sellerId} />
        <Button component={Link} to={`/services/${order.serviceId}`}>
          View service
        </Button>
      </Stack>
    </Paper>
  )
}
