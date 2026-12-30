import { Alert, Button, Stack, TextField, Typography } from '@mui/material'
import { useState } from 'react'
import { fieldErrors, problemMessage } from '../../api/problem'
import { formatSize, maxProofBytes, useDeliverOrder } from './useOrderActions'

/** The seller's "Mark as delivered" form on a paid order. */
export function DeliveryForm({ orderId }: { orderId: number }) {
  const deliver = useDeliverOrder(orderId)
  const [message, setMessage] = useState('')
  const [link, setLink] = useState('')
  const [file, setFile] = useState<File | null>(null)
  const errors = fieldErrors(deliver.error)

  const fileTooBig = !!file && file.size > maxProofBytes
  const hasProof = !!file || link.trim() !== ''
  const canSubmit = message.trim() !== '' && hasProof && !fileTooBig

  return (
    <Stack
      component="form"
      spacing={2}
      sx={{ alignSelf: 'stretch' }}
      aria-labelledby="deliver-title"
      onSubmit={(e) => {
        e.preventDefault()
        if (canSubmit) deliver.mutate({ message, link, file })
      }}
    >
      <Typography id="deliver-title" variant="h3" component="h2">
        Deliver your work
      </Typography>
      <Typography>
        Send the buyer a message and at least one proof: a file up to 20 MB, a
        link, or both. The buyer then approves it, or it completes on its own
        after 3 days.
      </Typography>
      <TextField
        label="Message for the buyer"
        multiline
        minRows={3}
        required
        value={message}
        onChange={(e) => setMessage(e.target.value)}
        error={!!errors.message}
        helperText={errors.message}
        slotProps={{ htmlInput: { maxLength: 2000 } }}
      />
      <TextField
        label="Link to the work (optional)"
        type="url"
        placeholder="https://"
        value={link}
        onChange={(e) => setLink(e.target.value)}
        error={!!errors.link}
        helperText={errors.link}
      />
      <Stack spacing={0.5} sx={{ alignItems: 'flex-start' }}>
        <Button variant="outlined" component="label">
          {file ? 'Choose another file' : 'Attach a file (optional)'}
          <input
            hidden
            type="file"
            onChange={(e) => setFile(e.target.files?.[0] ?? null)}
          />
        </Button>
        {file && (
          <Typography color={fileTooBig ? 'error' : 'text.secondary'}>
            {file.name} · {formatSize(file.size)}
            {fileTooBig && ' · too big, the limit is 20 MB'}
          </Typography>
        )}
        {errors.file && <Typography color="error">{errors.file}</Typography>}
      </Stack>

      {deliver.isError && !errors.message && !errors.link && !errors.file && (
        <Alert severity="error">
          {problemMessage(
            deliver.error,
            'Your delivery wasn’t sent. Please try again.',
          )}
        </Alert>
      )}
      <Button
        type="submit"
        variant="contained"
        disabled={!canSubmit || deliver.isPending}
        sx={{ alignSelf: 'flex-start' }}
      >
        {deliver.isPending ? 'Sending…' : 'Mark as delivered'}
      </Button>
    </Stack>
  )
}
