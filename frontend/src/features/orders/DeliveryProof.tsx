import {
  Alert,
  Button,
  Link as MuiLink,
  Paper,
  Stack,
  Typography,
} from '@mui/material'
import { problemMessage } from '../../api/problem'
import type { Delivery } from './useOrder'
import {
  formatSize,
  useApproveOrder,
  useDownloadProof,
} from './useOrderActions'

type Props = {
  orderId: number
  delivery: Delivery
  /** True for the buyer of a delivered order, who can approve it. */
  canApprove: boolean
}

export function DeliveryProof({ orderId, delivery, canApprove }: Props) {
  const approve = useApproveOrder(orderId)
  const download = useDownloadProof(orderId)

  return (
    <Paper
      variant="outlined"
      component="section"
      aria-labelledby="delivery-title"
      sx={{ p: 2, alignSelf: 'stretch' }}
    >
      <Stack spacing={1.5} sx={{ alignItems: 'flex-start' }}>
        <Typography id="delivery-title" variant="h3" component="h2">
          Delivery
        </Typography>
        <Typography color="text.secondary">
          Delivered {new Date(delivery.deliveredAt).toLocaleString()}
        </Typography>
        <Typography sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
          {delivery.message}
        </Typography>
        {delivery.link && (
          <MuiLink
            href={delivery.link}
            target="_blank"
            rel="noopener noreferrer"
            sx={{ overflowWrap: 'anywhere' }}
          >
            {delivery.link}
          </MuiLink>
        )}
        {delivery.fileName && (
          <Button
            variant="outlined"
            disabled={download.isPending}
            onClick={() => download.mutate(delivery.fileName!)}
          >
            Download {delivery.fileName}
            {delivery.fileSize != null && ` (${formatSize(delivery.fileSize)})`}
          </Button>
        )}
        {download.isError && (
          <Alert severity="error">The file couldn’t be downloaded.</Alert>
        )}

        {canApprove && (
          <>
            <Typography>
              Happy with the work? Approving completes the order and releases
              the payment to the seller. If you don’t respond, the order
              completes on its own on{' '}
              {new Date(delivery.autoCompleteAt).toLocaleDateString()}. If
              something is wrong, tell the seller in the chat first.
            </Typography>
            <Button
              variant="contained"
              disabled={approve.isPending}
              onClick={() => approve.mutate()}
            >
              {approve.isPending ? 'Approving…' : 'Approve and release payment'}
            </Button>
            {approve.isError && (
              <Alert severity="error">
                {problemMessage(
                  approve.error,
                  'The order couldn’t be approved. Please try again.',
                )}
              </Alert>
            )}
          </>
        )}
      </Stack>
    </Paper>
  )
}
