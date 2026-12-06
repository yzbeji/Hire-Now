import { Stack, Typography } from '@mui/material'
import { TermsContent } from '../features/terms/TermsContent'

const platformTerms = `
## 1. About HireNow
To be replaced with real Terms of Service.
`

export function TermsPage() {
    return (
    <Stack spacing={3}>
        <Typography variant="h4" component="h1">
        Terms of Service
        </Typography>
        <TermsContent markdown={platformTerms} />
    </Stack>
    )
}