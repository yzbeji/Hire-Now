import { ClientReviews } from '../reviews/ReviewList'
import {
    Alert,
    Box,
    Button,
    CircularProgress,
    Link as MuiLink,
    MenuItem,
    Paper,
    Stack,
    TextField,
    Typography,
} from '@mui/material'
import { useState } from 'react'
import { Link } from 'react-router'
import { PayoutsRequired } from '../payouts/PayoutsRequired'
import { usePayoutStatus } from '../payouts/usePayouts'
import { AcceptOrderDialog } from './AcceptOrderDialog'
import { DeclineOrderDialog } from './DeclineOrderDialog'
import { formatDate, formatDateOnly, formatPrice } from './orderFormat'
import { StatusChip } from './StatusChip'
import {
    orderStatuses,
    useSellerRequests,
    type OrderStatus,
    type SellerRequest,
} from './useOrders'

export function SellerRequests() {
    const [status, setStatus] = useState<OrderStatus | ''>('')
    const requests = useSellerRequests(status || undefined)
    const payouts = usePayoutStatus()
    const canAccept = payouts.data === 'Active'
    const [accepting, setAccepting] = useState<SellerRequest | null>(null)
    const [declining, setDeclining] = useState<SellerRequest | null>(null)

    return (
    <Stack spacing={2}>
        {requests.data?.some((request) => request.status === 'Requested') && payouts.isSuccess && !canAccept && (
        <PayoutsRequired />
        )}
        <TextField
        select
        size="small"
        label="Status"
        value={status}
        onChange={(e) => setStatus(e.target.value as OrderStatus | '')}
        sx={{ width: 220 }}
        >
        <MenuItem value="">All</MenuItem>
        {orderStatuses.map((s) => (
            <MenuItem key={s} value={s}>
            {s}
            </MenuItem>
        ))}
        </TextField>

        {requests.isPending && <CircularProgress aria-label="Loading requests" />}
        {requests.isError && (
        <Alert severity="error">
            Your requests couldn't be loaded. Refresh the page to try again.
        </Alert>
        )}
        {requests.data?.length === 0 && (
        <Typography color="text.secondary">
            {status ? `No ${status.toLowerCase()} requests.` : 'No requests yet.'}
        </Typography>
        )}

        <Stack component="ul" spacing={2} sx={{ listStyle: 'none', p: 0, m: 0 }}>
        {requests.data?.map((request) => (
            <RequestRow
            key={request.id}
            request={request}
            canAccept={canAccept}
            onAccept={() => setAccepting(request)}
            onDecline={() => setDeclining(request)}
            />
        ))}
        </Stack>

        {accepting && (
        <AcceptOrderDialog request={accepting} onClose={() => setAccepting(null)} />
        )}
        {declining && (
        <DeclineOrderDialog request={declining} onClose={() => setDeclining(null)} />
        )}
    </Stack>
    )
}

function RequestRow({
    request,
    canAccept,
    onAccept,
    onDecline,
}: {
    request: SellerRequest
    canAccept: boolean
    onAccept: () => void
    onDecline: () => void
}) {
    const [showReviews, setShowReviews] = useState(false)
    return (
    <Paper component="li" variant="outlined" sx={{ p: { xs: 2, sm: 3 } }}>
        <Stack
        direction={{ xs: 'column', md: 'row' }}
        spacing={2}
        sx={{ justifyContent: 'space-between', alignItems: { md: 'flex-start' } }}
        >
        <Box sx={{ minWidth: 0 }}>
            <Stack
            direction="row"
            spacing={1.5}
            sx={{ alignItems: 'center', flexWrap: 'wrap', rowGap: 1 }}
            >
            <Typography variant="h6" component="h2" sx={{ overflowWrap: 'anywhere' }}>
                <MuiLink component={Link} to={`/orders/${request.id}`}>
                {request.serviceTitle}
                </MuiLink>
            </Typography>
            <StatusChip status={request.status} />
            </Stack>
            <Typography color="text.secondary">
            From <MuiLink component={Link} to={`/profile/${encodeURIComponent(request.buyerId)}`}>
                {request.buyerName}
            </MuiLink> · {formatDate(request.createdAt)}
            {request.buyerRating != null && (
                <Button size="small" aria-expanded={showReviews} onClick={() => setShowReviews(!showReviews)}>
                    ★ {request.buyerRating.toFixed(1)} · {showReviews ? 'Hide reviews' : 'Client reviews'}
                </Button>
            )}
            </Typography>
            {showReviews && <ClientReviews buyerId={request.buyerId} />}
            <Typography sx={{ mt: 1, whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
            {request.message}
            </Typography>
            <Typography color="text.secondary" sx={{ mt: 1 }}>
            Budget: {formatPrice(request.budget)}
            {request.preferredDate && ` · Wanted by ${formatDate(request.preferredDate)}`}
            </Typography>
            {request.finalPrice !== null && (
            <Typography color="text.secondary">
                Final price: {formatPrice(request.finalPrice)}
                {request.deliveryDate && ` · Delivery ${formatDateOnly(request.deliveryDate)}`}
            </Typography>
            )}
            {request.declineReason && (
            <Typography color="text.secondary">Reason: {request.declineReason}</Typography>
            )}
        </Box>

        {request.status === 'Requested' && (
            <Stack direction="row" spacing={1} sx={{ flexShrink: 0 }}>
            <Button variant="contained" disabled={!canAccept} onClick={onAccept}>
                Accept
            </Button>
            <Button color="error" onClick={onDecline}>
                Decline
            </Button>
            </Stack>
        )}
        </Stack>
    </Paper>
    )
}
