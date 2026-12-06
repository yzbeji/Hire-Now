import {
  Alert,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Stack,
  TextField,
} from '@mui/material'
import { useState } from 'react'
import { fieldErrors, problemMessage } from '../../api/problem'
import {
  useAcceptRequest,
  useDeclineRequest,
  type SellerRequest,
} from './useSellerRequests'

type Props = { request: SellerRequest; onClose: () => void }

const today = () => new Date().toISOString().slice(0, 10)

export function AcceptDialog({ request, onClose }: Props) {
  const accept = useAcceptRequest()
  const [price, setPrice] = useState(
    request.budget != null ? String(Math.round(request.budget)) : '',
  )
  const [deliveryDate, setDeliveryDate] = useState(
    request.preferredDate?.slice(0, 10) ?? '',
  )
  const errors = fieldErrors(accept.error)

  const submit = () =>
    accept.mutate(
      { id: request.id, body: { finalPrice: Number(price), deliveryDate } },
      { onSuccess: onClose },
    )

  return (
    <Dialog
      open
      onClose={onClose}
      fullWidth
      maxWidth="sm"
      aria-labelledby="accept-title"
    >
      <DialogTitle id="accept-title">
        Accept &ldquo;{request.serviceTitle}&rdquo;
      </DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <TextField
            label="Final price (lei)"
            type="number"
            required
            value={price}
            onChange={(e) => setPrice(e.target.value)}
            error={!!errors.finalPrice}
            helperText={
              errors.finalPrice ??
              'Whole lei, within your listing’s price range. This is what the buyer pays.'
            }
            slotProps={{ htmlInput: { min: 2, step: 1 } }}
          />
          <TextField
            label="Delivery date"
            type="date"
            required
            value={deliveryDate}
            onChange={(e) => setDeliveryDate(e.target.value)}
            error={!!errors.deliveryDate}
            helperText={errors.deliveryDate}
            slotProps={{
              inputLabel: { shrink: true },
              htmlInput: { min: today() },
            }}
          />
          {accept.isError && !errors.finalPrice && !errors.deliveryDate && (
            <Alert severity="error">
              {problemMessage(
                accept.error,
                'The request couldn’t be accepted.',
              )}
            </Alert>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>Cancel</Button>
        <Button
          variant="contained"
          onClick={submit}
          disabled={accept.isPending || !price || !deliveryDate}
        >
          {accept.isPending ? 'Accepting…' : 'Accept and send price'}
        </Button>
      </DialogActions>
    </Dialog>
  )
}

export function DeclineDialog({ request, onClose }: Props) {
  const decline = useDeclineRequest()
  const [reason, setReason] = useState('')

  const submit = () =>
    decline.mutate(
      { id: request.id, body: { reason: reason.trim() || null } },
      { onSuccess: onClose },
    )

  return (
    <Dialog
      open
      onClose={onClose}
      fullWidth
      maxWidth="sm"
      aria-labelledby="decline-title"
    >
      <DialogTitle id="decline-title">
        Decline &ldquo;{request.serviceTitle}&rdquo;
      </DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <TextField
            label="Reason for the buyer (optional)"
            multiline
            minRows={3}
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            slotProps={{ htmlInput: { maxLength: 2000 } }}
          />
          {decline.isError && (
            <Alert severity="error">
              {problemMessage(
                decline.error,
                'The request couldn’t be declined.',
              )}
            </Alert>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>Cancel</Button>
        <Button
          variant="contained"
          color="error"
          onClick={submit}
          disabled={decline.isPending}
        >
          {decline.isPending ? 'Declining…' : 'Decline request'}
        </Button>
      </DialogActions>
    </Dialog>
  )
}
