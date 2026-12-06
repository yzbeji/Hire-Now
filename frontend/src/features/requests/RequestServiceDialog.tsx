import { useState } from 'react'
import {
    Alert,
    Button,
    Checkbox,
    Dialog,
    DialogActions,
    DialogContent,
    DialogTitle,
    FormControlLabel,
    FormHelperText,
    Link as MuiLink,
    Stack,
    TextField,
} from '@mui/material'
import { problemOf } from '../orders/useOrders'
import { SellerTermsDialog } from '../terms/SellerTermsLink'
import { useSellerTerms } from '../terms/useTerms'
import { useCreateRequest } from './useRequests'

type Props = {
    serviceId: number
    serviceTitle: string
    sellerId: string
    onClose: () => void
}

export function RequestServiceDialog({ serviceId, serviceTitle, sellerId, onClose }: Props) {
    const create = useCreateRequest(serviceId)
    const terms = useSellerTerms(sellerId)
    const [message, setMessage] = useState('')
    const [budget, setBudget] = useState('')
    const [preferredDate, setPreferredDate] = useState('')
    const [accepted, setAccepted] = useState(false)
    const [readingTerms, setReadingTerms] = useState(false)

    const termsMarkdown = terms.data?.markdown ?? ''
    const requiresTerms = termsMarkdown.length > 0
    // TODO: restore terms lookup error blocking once the terms endpoint is implemented.
    // const termsBlocking = terms.isPending || terms.isError || (requiresTerms && !accepted)
    const termsBlocking = terms.isPending || (requiresTerms && !accepted)
    const termsError = problemOf(create.error).errors.acceptedTerms?.[0]

    const submit = () =>
    create.mutate({
        message: message.trim(),
        budget: budget === '' ? null : Number(budget),
        preferredDate: preferredDate || null,
        acceptedTerms: requiresTerms && accepted,
    })

    return (
    <Dialog open onClose={onClose} fullWidth maxWidth="sm" aria-labelledby="request-title">
        <DialogTitle id="request-title">Request "{serviceTitle}"</DialogTitle>
        <DialogContent>
        {create.isSuccess ? (
            <Alert severity="success" sx={{ mt: 1 }}>
            Your request was sent. You can follow it in My orders.
            </Alert>
        ) : (
            <Stack spacing={2} sx={{ mt: 1 }}>
            <TextField
                label="What do you need?"
                multiline
                minRows={4}
                required
                value={message}
                onChange={(e) => setMessage(e.target.value)}
            />
            <TextField
                label="Your budget (optional)"
                type="number"
                value={budget}
                onChange={(e) => setBudget(e.target.value)}
            />
            <TextField
                label="Preferred date (optional)"
                type="date"
                value={preferredDate}
                onChange={(e) => setPreferredDate(e.target.value)}
                slotProps={{ inputLabel: { shrink: true } }}
            />

            {/*
            {terms.isError && (
                <Alert severity="error">
                The seller's terms couldn't be loaded. Close this window and try again.
                </Alert>
            )}
            */}
            {requiresTerms && (
                <div>
                <FormControlLabel
                    control={
                    <Checkbox
                        checked={accepted}
                        onChange={(e) => setAccepted(e.target.checked)}
                    />
                    }
                    label={
                    <>
                        I have read the{' '}
                        <MuiLink
                        component="button"
                        type="button"
                        onClick={(e) => {
                            e.preventDefault()
                            setReadingTerms(true)
                        }}
                        >
                        seller's terms
                        </MuiLink>
                    </>
                    }
                />
                {termsError && <FormHelperText error>{termsError}</FormHelperText>}
                </div>
            )}

            {create.isError && !termsError && (
                <Alert severity="error">Your request wasn't sent. Please try again.</Alert>
            )}
            </Stack>
        )}
        </DialogContent>
        <DialogActions>
        <Button onClick={onClose}>{create.isSuccess ? 'Close' : 'Cancel'}</Button>
        {!create.isSuccess && (
            <Button
            variant="contained"
            onClick={submit}
            disabled={create.isPending || !message.trim() || termsBlocking}
            >
            {create.isPending ? 'Sending…' : 'Send request'}
            </Button>
        )}
        </DialogActions>

        {readingTerms && (
        <SellerTermsDialog markdown={termsMarkdown} onClose={() => setReadingTerms(false)} />
        )}
    </Dialog>
    )
}