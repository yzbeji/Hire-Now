import { Chip, type ChipProps } from '@mui/material'
import type { OrderStatus } from './useOrders'

const colors: Record<OrderStatus, ChipProps['color']> = {
    Requested: 'warning',
    Accepted: 'info',
    Paid: 'info',
    Delivered: 'info',
    Completed: 'success',
    Declined: 'error',
    Cancelled: 'default',
}

export function StatusChip({ status }: { status: OrderStatus }) {
    return <Chip size="small" label={status} color={colors[status] ?? 'default'} />
}