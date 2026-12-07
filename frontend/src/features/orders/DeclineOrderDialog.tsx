import {
    Alert,
    Button,
    Dialog,
    DialogActions,
    DialogContent,
    DialogContentText,
    DialogTitle,
    Stack,
    TextField,
} from '@mui/material'
import { useState } from 'react'
import { problemOf, useDeclineOrder, type SellerRequest } from './useOrders'

export function DeclineOrderDialog({
    request,
    onClose,
}: {
    request: SellerRequest
    onClose: () => void
}) {
    const decline = useDeclineOrder()
    const [reason, setReason] = useState('')
    const problem = problemOf(decline.error)

    return (
    <Dialog open onClose={onClose} fullWidth maxWidth="xs" aria-labelledby="decline-title">
        <DialogTitle id="decline-title">Decline "{request.serviceTitle}"</DialogTitle>
        <DialogContent>
        <DialogContentText sx={{ mb: 2 }}>
            {request.buyerName} will see your reason. You can leave it empty.
        </DialogContentText>
        <Stack spacing={2}>
            <TextField
            label="Reason (optional)"
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            multiline
            minRows={3}
            error={reason.length > 2000 || Boolean(problem.errors.reason)}
            helperText={problem.errors.reason?.[0] ?? `${reason.length}/2000`}
            autoFocus
            />
            {problem.status === 409 && (
            <Alert severity="warning">
                {problem.detail ?? 'This request has changed.'} The list was refreshed.
            </Alert>
            )}
            {decline.isError && problem.status !== 409 && problem.status !== 400 && (
            <Alert severity="error">The request wasn't declined. Try again.</Alert>
            )}
        </Stack>
        </DialogContent>
        <DialogActions>
        <Button onClick={onClose}>{problem.status === 409 ? 'Close' : 'Cancel'}</Button>
        <Button
            variant="contained"
            color="error"
            disabled={decline.isPending || reason.length > 2000 || problem.status === 409}
            onClick={() =>
            decline.mutate(
                { id: request.id, reason: reason.trim() || undefined },
            { onSuccess: onClose },
            )
            }
        >
            Decline request
        </Button>
        </DialogActions>
    </Dialog>
    )
}