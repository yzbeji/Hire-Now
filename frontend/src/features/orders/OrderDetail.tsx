import { Alert, Box, Button, CircularProgress, Link as MuiLink, Paper, Stack, Typography } from '@mui/material'
import { useState } from 'react'
import { Link, useParams, useSearchParams } from 'react-router'
import { keycloak } from '../auth/keycloak'
import { useAuth } from '../auth/useAuth'
import { useCurrentUser } from '../auth/useCurrentUser'
import { OrderChatButton } from './OrderChatButton'
import { OrderPayment } from './OrderPayment'
import { DeliveryForm } from './DeliveryForm'
import { DeliveryProof } from './DeliveryProof'
import { useOrder } from './useOrder'
import { useWithdrawRequest } from '../requests/useRequests'
import { CancelOrderDialog } from './CancelOrderDialog'
import { formatDate, formatDateOnly, formatDateTime, formatPrice, isPast } from './orderFormat'
import { OrderTimeline } from './OrderTimeline'
import { StatusChip } from './StatusChip'
import { problemOf, type NextAction } from './useOrders'

//doar front
const pendingActions: Partial<Record<NextAction, string>> = {
    LeaveReview: 'Leave a review',
}

const supportEmail = 'support@hirenow.example' //tbd

function Field({ label, children }: { label: string; children: React.ReactNode }) {
    return (
    <Box>
        <Typography variant="caption" color="text.secondary">
        {label}
        </Typography>
        <Typography sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{children}</Typography>
    </Box>
    )
}

export function OrderDetail({ orderId: suppliedOrderId }: { orderId?: number } = {}) {
    const params = useParams()
    const orderId = suppliedOrderId !== undefined ? String(suppliedOrderId) : params.orderId ?? params.id
    const { isReady, isAuthenticated } = useAuth()
    const currentUser = useCurrentUser()
    const userId = currentUser.data?.id
    const validOrderId = orderId !== undefined && /^[1-9]\d*$/.test(orderId)
    const [searchParams] = useSearchParams()
    const returnedFrom = searchParams.get('payment')
    const query = useOrder(orderId, {
        waitForPayment: returnedFrom === 'success',
    })
    const withdraw = useWithdrawRequest()
    const [cancelling, setCancelling] = useState(false)

    if (!isReady) return <CircularProgress aria-label="Loading order" />
    if (!isAuthenticated) {
    return (
        <Stack spacing={2} sx={{ alignItems: 'flex-start' }}>
        <Typography>Sign in to view your order.</Typography>
        <Button variant="contained" onClick={() => keycloak.login()}>
            Sign in
        </Button>
        </Stack>
    )
    }

    if (!validOrderId) {
    return <Alert severity="error">Invalid order ID.</Alert>
    }

    if (currentUser.isError) {
    return (
        <Alert severity="error">
        Your account couldn't be loaded. Refresh the page to try again.
        </Alert>
    )
    }

    if (query.isPending && !query.isError) return <CircularProgress aria-label="Loading order" />
    if (query.isError) {
    return (
        <Alert severity="error">
        {problemOf(query.error).status === 404
            ? "This order doesn't exist or isn't yours."
            : "The order couldn't be loaded. Refresh the page to try again."}
        </Alert>
    )
    }

    const detail = query.data
    const { order, delivery } = detail
    const isBuyer = userId === order.buyerId
    const isSeller = userId === order.sellerId
    const pendingLabel = detail.nextAction ? pendingActions[detail.nextAction] : undefined
    const withdrawProblem = problemOf(withdraw.error)

    const isPaidBuyer = order.status === 'Paid' && detail.viewerRole === 'Buyer'
    const cancelKnown = detail.canCancel !== undefined
    const windowClosed =
    isPaidBuyer &&
    cancelKnown &&
    (!detail.canCancel || (detail.cancelDeadline != null && isPast(detail.cancelDeadline)))
    const canShowCancel = isPaidBuyer && cancelKnown && !windowClosed

    return (
    <Stack spacing={3}>
        <Paper variant="outlined" sx={{ p: { xs: 2, sm: 3 } }}>
        <Stack spacing={2}>
            <Stack direction="row" spacing={1.5} sx={{ alignItems: 'center', flexWrap: 'wrap', rowGap: 1 }}>
            <Typography variant="h5" component="h2" sx={{ overflowWrap: 'anywhere' }}>
                <MuiLink component={Link} to={`/services/${order.serviceId}`}>
                {order.serviceTitle}
                </MuiLink>
            </Typography>
            <StatusChip status={order.status} />
            </Stack>

            <Field label="Seller">{order.sellerName}</Field>
            <Field label="Buyer">{order.buyerName}</Field>
            <Field label="Requested on">{formatDate(order.createdAt)}</Field>
            <Field label="Requirements">{detail.requirements}</Field>
            {detail.desiredDeadline && (
            <Field label="Wanted by">{formatDate(detail.desiredDeadline)}</Field>
            )}
            <Field label="Final price">{formatPrice(order.finalPrice)}</Field>
            {detail.deliveryDate && (
            <Field label="Delivery date">{formatDateOnly(detail.deliveryDate)}</Field>
            )}

            {order.status === 'Declined' && (
            <Alert severity="error">
                Declined{detail.declineReason ? `: ${detail.declineReason}` : ' without a reason.'}
            </Alert>
            )}
            {order.status === 'Accepted' && detail.viewerRole === 'Buyer' && (
            <Alert severity="info">
                The provider accepted your request. Pay to confirm the order.
            </Alert>
            )}
            <OrderChatButton buyerId={order.buyerId} sellerId={order.sellerId} />
        </Stack>
        </Paper>

        {(order.status === 'Accepted' || detail.payment) && (
        <Paper variant="outlined" sx={{ p: { xs: 2, sm: 3 } }}>
            <OrderPayment detail={detail} isBuyer={isBuyer} returnedFrom={returnedFrom} />
        </Paper>
        )}

        {isSeller && order.status === 'Paid' && (
        <Paper variant="outlined" sx={{ p: { xs: 2, sm: 3 } }}>
            <DeliveryForm orderId={order.id} />
        </Paper>
        )}

        {delivery && (
        <Paper variant="outlined" sx={{ p: { xs: 2, sm: 3 } }}>
            <DeliveryProof
            orderId={order.id}
            delivery={delivery}
            canApprove={isBuyer && order.status === 'Delivered'}
            />
        </Paper>
        )}

        {canShowCancel && (
        <Paper variant="outlined" sx={{ p: { xs: 2, sm: 3 } }}>
            <Typography variant="h6" component="h2" gutterBottom>
            Changed your plans?
            </Typography>
            <Typography color="text.secondary" sx={{ mb: 2 }}>
            You can cancel for a full refund
            {detail.cancelDeadline && ` until ${formatDateTime(detail.cancelDeadline)}`}.
            </Typography>
            <Button color="error" variant="outlined" onClick={() => setCancelling(true)}>
            Cancel order
            </Button>
        </Paper>
        )}

        {windowClosed && (
        <Alert severity="info">
            The cancellation window
            {detail.cancelDeadline && ` closed on ${formatDateTime(detail.cancelDeadline)}`} has
            ended, so this order can no longer be cancelled. If something is wrong, contact{' '}
            <MuiLink href={`mailto:${supportEmail}`}>support</MuiLink>.
        </Alert>
        )}

        {order.status === 'Cancelled' && detail.viewerRole === 'Seller' && (
        <Alert severity="warning">The buyer cancelled this order. You won't be paid for it.</Alert>
        )}

        {(detail.nextAction === 'AcceptOrDecline' || pendingLabel || detail.canWithdraw) && (
        <Paper variant="outlined" sx={{ p: { xs: 2, sm: 3 } }}>
            <Typography variant="h6" component="h2" gutterBottom>
            Next action
            </Typography>
            <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', rowGap: 1 }}>
            {detail.nextAction === 'AcceptOrDecline' && (
                <Button component={Link} to="/seller/requests" variant="contained">
                Review in Requests
                </Button>
            )}
            {pendingLabel && (
                <Button variant="contained" disabled>
                {pendingLabel}
                </Button>
            )}
            {detail.canWithdraw && (
                <Button
                color="error"
                disabled={withdraw.isPending}
                onClick={() => withdraw.mutate(order.id)}
                >
                Withdraw request
                </Button>
            )}
            </Stack>
            {pendingLabel && (
            <Typography variant="body2" color="text.secondary" sx={{ mt: 1 }}>
                This step isn't available yet.
            </Typography>
            )}
            {withdraw.isError && (
            <Alert severity="error" sx={{ mt: 2 }}>
                {withdrawProblem.status === 409
                ? (withdrawProblem.detail ?? 'This order can no longer be withdrawn.')
                : "The request wasn't withdrawn. Try again."}
            </Alert>
            )}
        </Paper>
        )}

        <Paper variant="outlined" sx={{ p: { xs: 2, sm: 3 } }}>
        <Typography variant="h6" component="h2" gutterBottom>
            Timeline
        </Typography>
        <OrderTimeline timeline={detail.timeline} />
        </Paper>

        {cancelling && (
        <CancelOrderDialog
            order={order}
            deadline={detail.cancelDeadline ?? null}
            onClose={() => setCancelling(false)}
        />
        )}
    </Stack>
    )
}
