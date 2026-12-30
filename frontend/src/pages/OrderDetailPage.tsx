import { Stack, Typography } from '@mui/material'
import { useParams } from 'react-router'
import { OrderDetail } from '../features/orders/OrderDetail'

export function OrderDetailPage() {
  const { id } = useParams()
  return (
    <Stack spacing={3}>
      <Typography variant="h4" component="h1">
        Order #{id}
      </Typography>
      <OrderDetail orderId={Number(id)} />
    </Stack>
  )
}