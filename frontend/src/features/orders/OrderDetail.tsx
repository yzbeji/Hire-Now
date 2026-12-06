import {
  Alert,
  Button,
  Chip,
  CircularProgress,
  Paper,
  Stack,
  Typography,
} from '@mui/material'
import { Link, useParams, useSearchParams } from 'react-router'
import { useAuth } from '../auth/useAuth'
import { useCurrentUser } from '../auth/useCurrentUser'
import { keycloak } from '../auth/keycloak'
import { DeliveryForm } from './DeliveryForm'
import { DeliveryProof } from './DeliveryProof'
import { OrderChatButton } from './OrderChatButton'
import { OrderPayment } from './OrderPayment'
import { useOrder } from './useOrder'

export function OrderDetail() {
  const { orderId } = useParams()
  const { isReady, isAuthenticated } = useAuth()
  const [params] = useSearchParams()
  const returnedFrom = params.get('payment')
  const { data: user } = useCurrentUser()
  const detail = useOrder(orderId, {
    waitForPayment: returnedFrom === 'success',
  })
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
  const { order, requirements, deliveryDate, delivery } = detail.data
  const isBuyer = user?.id === order.buyerId
  const isSeller = user?.id === order.sellerId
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
          <Typography>Final price: {order.finalPrice} lei</Typography>
        )}
        {deliveryDate && <Typography>Delivery date: {deliveryDate}</Typography>}
        <OrderPayment
          detail={detail.data}
          isBuyer={isBuyer}
          returnedFrom={returnedFrom}
        />
        {isSeller && order.status === 'Paid' && (
          <DeliveryForm orderId={order.id} />
        )}
        {delivery && (
          <DeliveryProof
            orderId={order.id}
            delivery={delivery}
            canApprove={isBuyer && order.status === 'Delivered'}
          />
        )}
        <OrderChatButton buyerId={order.buyerId} sellerId={order.sellerId} />
        <Button component={Link} to={`/services/${order.serviceId}`}>
          View service
        </Button>
      </Stack>
    </Paper>
  )
}
