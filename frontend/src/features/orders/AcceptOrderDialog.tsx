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
import { problemOf, useAcceptOrder, type SellerRequest } from './useOrders'

export function AcceptOrderDialog({
    request,
    onClose,
}: {
    request: SellerRequest
    onClose: () => void
}) {
    const accept = useAcceptOrder()
    const [finalPrice, setFinalPrice] = useState(
    request.budget &&
        request.budget >= request.minimumPrice &&
        request.budget <= request.maximumPrice
        ? String(Math.round(request.budget))
        : '',
    )
    const [deliveryDate, setDeliveryDate] = useState('')
    const [submitted, setSubmitted] = useState(false)

  const today = new Date().toISOString().slice(0, 10) // backend compares in UTC
    const price = Number(finalPrice)
    const clientErrors = {
    finalPrice:
        finalPrice.trim() === '' ||
        !Number.isInteger(price) ||
        price < request.minimumPrice ||
        price > request.maximumPrice
        ? `Enter a whole number between ${request.minimumPrice} and ${request.maximumPrice}.`
        : undefined,
    deliveryDate:
        !deliveryDate || deliveryDate < today
        ? 'Choose a delivery date that is not in the past.'
        : undefined,
    }

    const problem = problemOf(accept.error)
    const priceError =
    (submitted ? clientErrors.finalPrice : undefined) ??
    problem.errors.finalPrice?.[0]
    const dateError =
    (submitted ? clientErrors.deliveryDate : undefined) ??
    problem.errors.deliveryDate?.[0]

    function submit() {
    setSubmitted(true)
    if (clientErrors.finalPrice || clientErrors.deliveryDate) return
    accept.mutate({ id: request.id, finalPrice: price, deliveryDate }, { onSuccess: onClose })
    }

    return (
    <Dialog open onClose={onClose} fullWidth maxWidth="xs" aria-labelledby="accept-title">
        <DialogTitle id="accept-title">Accept "{request.serviceTitle}"</DialogTitle>
        <DialogContent>
        <DialogContentText sx={{ mb: 2 }}>
            Set the final price and a delivery date. {request.buyerName} will be
            asked to pay.
        </DialogContentText>
        <Stack spacing={2}>
            <TextField
            label="Final price"
            type="number"
            value={finalPrice}
            onChange={(e) => setFinalPrice(e.target.value)}
            error={Boolean(priceError)}
            helperText={
                priceError ??
                `Your range: ${request.minimumPrice}–${request.maximumPrice}`
            }
            slotProps={{
                htmlInput: { min: request.minimumPrice, max: request.maximumPrice, step: 1 },
            }}
            required
            autoFocus
            />
            <TextField
            label="Delivery date"
            type="date"
            value={deliveryDate}
            onChange={(e) => setDeliveryDate(e.target.value)}
            error={Boolean(dateError)}
            helperText={dateError}
            slotProps={{
                inputLabel: { shrink: true },
                htmlInput: { min: today },
            }}
            required
            />
            {problem.status === 409 && (
            <Alert severity="warning">
                {problem.detail ?? 'This request has changed.'} The list was refreshed.
            </Alert>
            )}
            {accept.isError && problem.status !== 409 && problem.status !== 400 && (
            <Alert severity="error">The request wasn't accepted. Try again.</Alert>
            )}
        </Stack>
        </DialogContent>
        <DialogActions>
        <Button onClick={onClose}>{problem.status === 409 ? 'Close' : 'Cancel'}</Button>
        <Button
            variant="contained"
            disabled={accept.isPending || problem.status === 409}
            onClick={submit}
        >
            Accept request
        </Button>
        </DialogActions>
    </Dialog>
    )
}