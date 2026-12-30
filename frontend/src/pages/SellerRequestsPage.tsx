import { Stack, Typography } from '@mui/material'
import { SellerRequests } from '../features/orders/SellerRequests'

export function SellerRequestsPage() {
    return (
    <Stack spacing={3}>
        <Typography variant="h4" component="h1">
        Requests
        </Typography>
        <SellerRequests />
    </Stack>
    )
}