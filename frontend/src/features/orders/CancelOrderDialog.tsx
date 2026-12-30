import {
    Alert,
    Button,
    Dialog,
    DialogActions,
    DialogContent,
    DialogContentText,
    DialogTitle,
} from '@mui/material'
import { formatDateTime, formatPrice } from './orderFormat'
import { problemOf, useCancelOrder, type OrderSummary } from './useOrders'

export function CancelOrderDialog({
    order,
    deadline,
    onClose,
}: {
    order: OrderSummary
    deadline: string | null
    onClose: () => void
}) {
    const cancel = useCancelOrder()
    const problem = problemOf(cancel.error)
    const windowClosed = problem.status === 409

    return (
    <Dialog open onClose={onClose} fullWidth maxWidth="xs" aria-labelledby="cancel-order-title">
        <DialogTitle id="cancel-order-title">Cancel "{order.serviceTitle}"?</DialogTitle>
        <DialogContent>
        <DialogContentText>
            You'll get a full refund of {formatPrice(order.finalPrice)} through Stripe, and{' '}
            {order.sellerName} won't be paid. The refund can take a few days to show up on your
            statement.
            {deadline && ` You can cancel until ${formatDateTime(deadline)}.`}
        </DialogContentText>
        {windowClosed && (
            <Alert severity="warning" sx={{ mt: 2 }}>
            {problem.detail ?? "This order can't be cancelled anymore."} The page was refreshed.
            </Alert>
        )}
        {cancel.isError && !windowClosed && (
            <Alert severity="error" sx={{ mt: 2 }}>
            The order wasn't cancelled and you weren't refunded. Try again, or contact support if
            it keeps happening.
            </Alert>
        )}
        </DialogContent>
        <DialogActions>
        <Button onClick={onClose}>{windowClosed ? 'Close' : 'Keep order'}</Button>
        {!windowClosed && (
            <Button
            variant="contained"
            color="error"
            disabled={cancel.isPending}
            onClick={() => cancel.mutate(order.id, { onSuccess: onClose })}
            >
            Cancel order and refund
            </Button>
        )}
        </DialogActions>
    </Dialog>
    )
}