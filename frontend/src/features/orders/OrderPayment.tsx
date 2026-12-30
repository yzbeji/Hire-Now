import { Alert, Button, Stack } from '@mui/material'
import { problemMessage } from '../../api/problem'
import type { OrderDetail } from './useOrder'
import { usePayOrder } from './useOrderActions'

type Props = {
  detail: OrderDetail
  isBuyer: boolean
  /** "success" or "cancelled" when Stripe Checkout has just sent the buyer back. */
  returnedFrom: string | null
}

const paymentNotices = {
  Held: {
    severity: 'info',
    text: 'Payment held by HireNow. The seller is paid once the buyer approves the delivery.',
  },
  PayoutPending: {
    severity: 'warning',
    text: 'Payout pending. HireNow is sending the payment to the seller and will try again automatically.',
  },
  Released: {
    severity: 'success',
    text: 'Payment released to the seller.',
  },
} as const

export function OrderPayment({ detail, isBuyer, returnedFrom }: Props) {
  const { order, payment } = detail
  const pay = usePayOrder(order.id)
  const awaitingPayment = order.status === 'Accepted'

  return (
    <Stack spacing={2} sx={{ alignSelf: 'stretch' }}>
      {payment && (
        <Alert severity={paymentNotices[payment].severity}>
          {paymentNotices[payment].text}
        </Alert>
      )}

      {awaitingPayment && isBuyer && returnedFrom === 'success' && (
        <Alert severity="info" role="status">
          Thanks. We’re confirming your payment with Stripe. This page updates
          on its own.
        </Alert>
      )}
      {awaitingPayment && returnedFrom === 'cancelled' && isBuyer && (
        <Alert severity="warning">
          The payment was cancelled and you haven’t been charged. You can try
          again whenever you’re ready.
        </Alert>
      )}

      {awaitingPayment && isBuyer && returnedFrom !== 'success' && order.finalPrice != null && (
        <Stack spacing={1} sx={{ alignItems: 'flex-start' }}>
          <Button
            variant="contained"
            disabled={pay.isPending || pay.isSuccess}
            onClick={() => pay.mutate()}
          >
            {pay.isPending || pay.isSuccess
              ? 'Opening secure checkout…'
              : `Pay now · ${order.finalPrice} lei`}
          </Button>
          {pay.isError && (
            <Alert severity="error">
              {problemMessage(
                pay.error,
                'Checkout couldn’t be opened. Please try again.',
              )}
            </Alert>
          )}
        </Stack>
      )}
    </Stack>
  )
}
