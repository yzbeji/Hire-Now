import { Alert, Button } from '@mui/material'
import { Link } from 'react-router'

/** Shown instead of accepting requests until Stripe can pay the seller. */
export function PayoutsRequired() {
  return (
    <Alert
      severity="warning"
      action={
        <Button component={Link} to="/seller/payouts" color="inherit">
          Set up payouts
        </Button>
      }
    >
      Connect your payout account before you accept requests, so you can be paid
      for your work.
    </Alert>
  )
}
