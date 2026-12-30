import { Stack, Typography } from '@mui/material'
import { TermsEditor } from '../features/terms/TermsEditor'

export function SellerTermsPage() {
    return (
    <Stack spacing={3}>
        <Typography variant="h4" component="h1">
        My Terms of Service
        </Typography>
        <TermsEditor />
    </Stack>
    )
}