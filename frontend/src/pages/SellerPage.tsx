import { Button, Stack, Typography } from '@mui/material'
import { Link } from 'react-router'
import { AreaNotice } from '../components/AreaNotice'
import { SellerRequests } from '../features/requests/SellerRequests'

export function SellerPage() {
  return (
    <Stack spacing={4}>
      <AreaNotice title="Seller area" tone="provider">
        <Stack spacing={2}>
          <Typography variant="body1">
            Answer requests, deliver your work and get paid.
          </Typography>
          <Stack
            direction="row"
            spacing={2}
            sx={{ flexWrap: 'wrap', rowGap: 2 }}
          >
            <Button component={Link} to="/seller/listings" variant="contained">
              My services
            </Button>
            <Button
              component={Link}
              to="/seller/listings/new"
              variant="outlined"
            >
              Create a listing
            </Button>
            <Button component={Link} to="/seller/terms" variant="outlined">
              My terms of service
            </Button>
            <Button component={Link} to="/seller/requests" variant="outlined">
              All requests
            </Button>
            <Button component={Link} to="/seller/payouts" variant="outlined">
              Payouts
            </Button>
          </Stack>
        </Stack>
      </AreaNotice>
      <SellerRequests />
    </Stack>
  )
}