import { Stack } from '@mui/material'
import { AreaNotice } from '../components/AreaNotice'
import { PayoutSettings } from '../features/payouts/PayoutSettings'

export function PayoutsPage() {
  return (
    <Stack spacing={3}>
      <AreaNotice title="Payouts" tone="provider">
        Connect the account where you get paid for completed orders.
      </AreaNotice>
      <PayoutSettings />
    </Stack>
  )
}
