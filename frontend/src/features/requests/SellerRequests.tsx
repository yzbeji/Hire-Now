import {
  Alert,
  Button,
  Chip,
  CircularProgress,
  Paper,
  Stack,
  Typography,
} from '@mui/material'
import { useState } from 'react'
import { Link } from 'react-router'
import { PayoutsRequired } from '../payouts/PayoutsRequired'
import { usePayoutStatus } from '../payouts/usePayouts'
import { AcceptDialog, DeclineDialog } from './RequestDecisionDialogs'
import { useSellerRequests, type SellerRequest } from './useSellerRequests'

type Decision = { kind: 'accept' | 'decline'; request: SellerRequest }

export function SellerRequests() {
  const requests = useSellerRequests()
  const payouts = usePayoutStatus()
  const [decision, setDecision] = useState<Decision | null>(null)
  const canAccept = payouts.data === 'Active'
  const hasNewRequests = requests.data?.some((r) => r.status === 'Requested')

  return (
    <Stack
      component="section"
      spacing={2}
      sx={{ maxWidth: 960 }}
      aria-labelledby="requests-title"
    >
      <Typography id="requests-title" variant="h3" component="h2">
        Requests and orders
      </Typography>

      {hasNewRequests && payouts.isSuccess && !canAccept && <PayoutsRequired />}
      {requests.isPending && <CircularProgress aria-label="Loading requests" />}
      {requests.isError && (
        <Alert severity="error">Your requests couldn’t be loaded.</Alert>
      )}
      {requests.data?.length === 0 && (
        <Typography>No one has requested your services yet.</Typography>
      )}

      <Stack component="ul" spacing={2} sx={{ listStyle: 'none', p: 0, m: 0 }}>
        {requests.data?.map((r) => (
          <Paper key={r.id} component="li" variant="outlined" sx={{ p: 2 }}>
            <Stack
              direction="row"
              spacing={1.5}
              sx={{ alignItems: 'center', flexWrap: 'wrap' }}
            >
              <Typography variant="h6" component="h3">
                {r.serviceTitle}
              </Typography>
              <Chip size="small" label={r.status} variant="outlined" />
            </Stack>
            <Typography color="text.secondary">
              Received {new Date(r.createdAt).toLocaleDateString()}
              {r.budget != null && ` · Budget ${r.budget} lei`}
              {r.preferredDate &&
                ` · Wanted by ${new Date(r.preferredDate).toLocaleDateString()}`}
            </Typography>
            <Typography
              sx={{ mt: 1, whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}
            >
              {r.message}
            </Typography>
            {r.finalPrice != null && (
              <Typography>Final price: {r.finalPrice} lei</Typography>
            )}
            <Stack
              direction="row"
              spacing={1}
              sx={{ mt: 1, flexWrap: 'wrap', rowGap: 1 }}
            >
              {r.status === 'Requested' && (
                <>
                  <Button
                    variant="contained"
                    disabled={!canAccept}
                    onClick={() => setDecision({ kind: 'accept', request: r })}
                  >
                    Accept
                  </Button>
                  <Button
                    variant="outlined"
                    onClick={() => setDecision({ kind: 'decline', request: r })}
                  >
                    Decline
                  </Button>
                </>
              )}
              <Button component={Link} to={`/orders/${r.id}`}>
                View order
              </Button>
            </Stack>
          </Paper>
        ))}
      </Stack>

      {decision?.kind === 'accept' && (
        <AcceptDialog
          request={decision.request}
          onClose={() => setDecision(null)}
        />
      )}
      {decision?.kind === 'decline' && (
        <DeclineDialog
          request={decision.request}
          onClose={() => setDecision(null)}
        />
      )}
    </Stack>
  )
}
