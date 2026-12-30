import {
    Button,
    Dialog,
    DialogActions,
    DialogContent,
    DialogTitle,
} from '@mui/material'
import { useState } from 'react'
import { TermsContent } from './TermsContent'
import { useSellerTerms } from './useTerms'

export function SellerTermsDialog({
    markdown,
    onClose,
}: {
    markdown: string
    onClose: () => void
}) {
    return (
    <Dialog open onClose={onClose} fullWidth maxWidth="md" scroll="paper" aria-labelledby="seller-terms-title">
        <DialogTitle id="seller-terms-title">Terms of Service</DialogTitle>
        <DialogContent dividers>
        <TermsContent markdown={markdown} />
        </DialogContent>
        <DialogActions>
        <Button onClick={onClose}>Close</Button>
        </DialogActions>
    </Dialog>
    )
}

export function SellerTermsLink({ sellerId }: { sellerId: string }) {
    const terms = useSellerTerms(sellerId)
    const [open, setOpen] = useState(false)
    const markdown = terms.data?.markdown

    if (!markdown) return null

    return (
    <>
        <Button
        variant="text"
        color="inherit"
        sx={{ textDecoration: 'underline', textUnderlineOffset: 4 }}
        onClick={() => setOpen(true)}
        >
        Terms of Service
        </Button>
        {open && <SellerTermsDialog markdown={markdown} onClose={() => setOpen(false)} />}
    </>
    )
}