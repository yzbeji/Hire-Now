import {
    Alert,
    CircularProgress,
    Link as MuiLink,
    Paper,
    Stack,
    Tab,
    Tabs,
    Typography,
} from '@mui/material'
import { useState } from 'react'
import { Link } from 'react-router'
import { formatDate, formatPrice } from './orderFormat'
import { StatusChip } from './StatusChip'
import { useOrderHistory, type OrderGroup } from './useOrders'

const tabs: { value: OrderGroup | 'all'; label: string }[] = [
    { value: 'all', label: 'All' },
    { value: 'active', label: 'Active' },
    { value: 'completed', label: 'Completed' },
    { value: 'cancelled', label: 'Cancelled' },
]

export function MyOrders() {
    const [group, setGroup] = useState<OrderGroup | 'all'>('all')
    const orders = useOrderHistory(group === 'all' ? undefined : group)

    return (
    <Stack spacing={2}>
        <Tabs
        value={group}
        onChange={(_, value) => setGroup(value)}
        aria-label="Order filter"
        variant="scrollable"
        >
        {tabs.map((t) => (
            <Tab key={t.value} value={t.value} label={t.label} />
        ))}
        </Tabs>

        {orders.isPending && <CircularProgress aria-label="Loading orders" />}
        {orders.isError && (
        <Alert severity="error">
            Your orders couldn't be loaded. Refresh the page to try again.
        </Alert>
        )}
        {orders.data?.length === 0 && (
        <Typography color="text.secondary">No orders here yet.</Typography>
        )}

        <Stack component="ul" spacing={2} sx={{ listStyle: 'none', p: 0, m: 0 }}>
        {orders.data?.map((order) => (
            <Paper key={order.id} component="li" variant="outlined" sx={{ p: { xs: 2, sm: 3 } }}>
            <Stack
                direction={{ xs: 'column', sm: 'row' }}
                spacing={1}
                sx={{ justifyContent: 'space-between', alignItems: { sm: 'center' } }}
            >
                <div>
                <Typography variant="h6" component="h2" sx={{ overflowWrap: 'anywhere' }}>
                    <MuiLink component={Link} to={`/orders/${order.id}`}>
                    {order.serviceTitle}
                    </MuiLink>
                </Typography>
                <Typography color="text.secondary">
                    Seller: {order.sellerName} · Buyer: {order.buyerName}
                </Typography>
                <Typography color="text.secondary">
                    Price: {formatPrice(order.finalPrice)} · {formatDate(order.createdAt)}
                </Typography>
                </div>
                <StatusChip status={order.status} />
            </Stack>
            </Paper>
        ))}
        </Stack>
    </Stack>
    )
}