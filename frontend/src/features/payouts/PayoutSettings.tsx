import {
  Alert,
  Button,
  Chip,
  CircularProgress,
  Paper,
  Stack,
  Typography,
} from '@mui/material'
import { useEffect, useRef } from 'react'
import { useSearchParams } from 'react-router'
import { problemMessage } from '../../api/problem'
import {
  payoutStatusLabels,
  usePayoutStatus,
  useStartOnboarding,
} from './usePayouts'

export function PayoutSettings() {
  const [params] = useSearchParams()
  const returned = params.get('payouts')
  const status = usePayoutStatus({ waitForStripe: returned === 'done' })
  const onboarding = useStartOnboarding()

  // Stripe sends the seller here when the onboarding link has expired: get a new one straight away.
  const restarted = useRef(false)
  useEffect(() => {
    if (returned === 'expired' && !restarted.current) {
      restarted.current = true
      onboarding.mutate()
    }
  }, [returned, onboarding])

  if (status.isPending)
    return <CircularProgress aria-label="Loading payout status" />
  if (status.isError)
    return (
      <Alert severity="error">Your payout status couldn't be loaded.</Alert>
    )

  const current = status.data
  return (
    <Paper sx={{ p: 3, maxWidth: 720 }}>
      <Stack spacing={2} sx={{ alignItems: 'flex-start' }}>
        <Typography variant="h3" component="h2">
          Payout account
        </Typography>
        <Chip
          label={payoutStatusLabels[current]}
          color={current === 'Active' ? 'success' : 'default'}
          variant={current === 'Active' ? 'filled' : 'outlined'}
        />

        {returned === 'done' && current !== 'Active' && (
          <Alert severity="info">
            Thanks. Stripe is checking your details, which can take a few
            minutes. This page shows Active once they're done.
          </Alert>
        )}

        {current === 'Active' ? (
          <Typography>
            Your payouts are set up. When a buyer approves your work, HireNow
            sends you the price minus the platform fee.
          </Typography>
        ) : (
          <>
            <Typography>
              HireNow pays you through Stripe. Stripe asks for your details and
              a bank account on its own secure page, then sends you back here.
              You need an active payout account before you can accept requests.
            </Typography>
            <Button
              variant="contained"
              disabled={onboarding.isPending || onboarding.isSuccess}
              onClick={() => onboarding.mutate()}
            >
              {onboarding.isPending || onboarding.isSuccess
                ? 'Opening Stripe…'
                : current === 'Pending'
                  ? 'Finish setting up payouts'
                  : 'Set up payouts'}
            </Button>
          </>
        )}

        {onboarding.isError && (
          <Alert severity="error">
            {problemMessage(
              onboarding.error,
              "Stripe couldn't be opened. Please try again.",
            )}
          </Alert>
        )}
      </Stack>
    </Paper>
  )
}
