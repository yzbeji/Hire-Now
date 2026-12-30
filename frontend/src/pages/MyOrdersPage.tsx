import { Stack, Typography } from '@mui/material'
import { MyOrders } from '../features/orders/MyOrders'

export function MyOrdersPage() {
  return (
    <Stack spacing={3}>
      <Typography variant="h4" component="h1">
        My orders
      </Typography>
      <MyOrders />
    </Stack>
  )
}