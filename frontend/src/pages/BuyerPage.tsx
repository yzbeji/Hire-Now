import { Alert, Button, Chip, CircularProgress, Link as MuiLink, Paper, Stack, Typography } from '@mui/material'
import { Link } from 'react-router'
import { AreaNotice } from '../components/AreaNotice'
import { useMyRequests, useWithdrawRequest } from '../features/requests/useRequests'

export function BuyerPage() {
  const requests = useMyRequests()
  const withdraw = useWithdrawRequest()

  return (
    <Stack spacing={3} sx={{ maxWidth: 960 }}>
      <AreaNotice title="Buyer area" tone="seeker">
        Your requests and orders will appear here.
      </AreaNotice>

      <Button component={Link} to="/buyer/feed" variant="outlined">
        View following feed
      </Button>

      {requests.isPending && <CircularProgress aria-label="Loading your requests" />}
      {requests.isError && <Alert severity="error">Your requests couldn't be loaded.</Alert>}
      {requests.data?.length === 0 && (
        <Typography>You haven't requested any services yet.</Typography>
      )}

      <Stack component="ul" spacing={2} sx={{ listStyle: 'none', p: 0, m: 0 }}>
        {requests.data?.map((r) => (
          <Paper key={r.id} component="li" variant="outlined" sx={{ p: 2 }}>
            <Stack direction="row" spacing={1.5} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
              <Typography variant="h6" component="h2">
                <MuiLink component={Link} to={`/services/${r.serviceId}`}>
                  {r.serviceTitle}
                </MuiLink>
              </Typography>
              <Chip size="small" label={r.status} variant="outlined" />
            </Stack>
            <Typography color="text.secondary">
              Sent {new Date(r.createdAt).toLocaleDateString()}
              {r.budget != null && ` · Budget ${r.budget}`}
            </Typography>
            <Typography sx={{ mt: 1, overflowWrap: 'anywhere' }}>{r.message}</Typography>
            {r.finalPrice != null && (
              <Typography>Final price: {r.finalPrice}</Typography>
            )}
            {r.declineReason && (
              <Typography sx={{ overflowWrap: 'anywhere' }}>
                Decline reason: {r.declineReason}
              </Typography>
            )}
            <Stack direction="row" spacing={1} sx={{ alignItems: 'center', mt: 1 }}>
              <Button component={Link} to={`/orders/${r.id}`}>View order</Button>
            </Stack>
            {(r.status === 'Pending' || r.status === 'Accepted') && (
              <Button
                sx={{ mt: 1 }}
                disabled={withdraw.isPending}
                onClick={() => withdraw.mutate(r.id)}
              >
                {withdraw.isPending && withdraw.variables === r.id ? 'Withdrawing…' : 'Withdraw'}
              </Button>
            )}
            {withdraw.isError && withdraw.variables === r.id && (
              <Alert severity="error" sx={{ mt: 1 }}>
                Your request couldn't be withdrawn. Please try again.
              </Alert>
            )}
          </Paper>
        ))}
      </Stack>
    </Stack>
  )
}
