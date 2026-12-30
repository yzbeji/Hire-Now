import { Alert, Button, CircularProgress, Stack, Tab, Tabs, TextField, Typography } from '@mui/material'
import { useState } from 'react'
import { problemOf } from '../orders/useOrders'
import { TermsContent } from './TermsContent'
import { maxTermsLength, useMyTerms, useSaveMyTerms } from './useTerms'

export function TermsEditor() {
    const terms = useMyTerms()
    const save = useSaveMyTerms()
    const [draft, setDraft] = useState<string | null>(null)
    const [tab, setTab] = useState<'write' | 'preview'>('write')

    if (terms.isPending) return <CircularProgress aria-label="Loading your terms" />
    if (terms.isError) {
    return <Alert severity="error">Your terms couldn't be loaded. Refresh the page to try again.</Alert>
    }

    const saved = terms.data.markdown
    const value = draft ?? saved
    const tooLong = value.length > maxTermsLength
    const dirty = value !== saved
    const serverError = problemOf(save.error).errors.markdown?.[0]

    return (
    <Stack spacing={2} sx={{ maxWidth: 800 }}>
        <Typography color="text.secondary">
        Clients read these before they send you a request. Markdown is supported. Leave it empty
        if you don't want terms.
        </Typography>

        <Tabs value={tab} onChange={(_, v) => setTab(v)} aria-label="Editor mode">
        <Tab value="write" label="Write" />
        <Tab value="preview" label="Preview" />
        </Tabs>

        {tab === 'write' ? (
        <TextField
            label="Terms of Service"
            value={value}
            onChange={(e) => {
            setDraft(e.target.value)
            save.reset()
        }}
            multiline
            minRows={12}
            error={tooLong || Boolean(serverError)}
            helperText={serverError ?? `${value.length}/${maxTermsLength}`}
        />
        ) : value.trim() ? (
        <TermsContent markdown={value} />
        ) : (
        <Typography color="text.secondary">Nothing to preview yet.</Typography>
        )}

        {save.isSuccess && !dirty && <Alert severity="success">Your terms were saved.</Alert>}
        {save.isError && !serverError && (
        <Alert severity="error">Your terms weren't saved. Try again.</Alert>
        )}

        <Stack direction="row" spacing={1}>
        <Button
            variant="contained"
            disabled={!dirty || tooLong || save.isPending}
            onClick={() => save.mutate(value, { onSuccess: () => setDraft(null) })}
        >
            Save terms
        </Button>
        {dirty && (
            <Button onClick={() => setDraft(null)} disabled={save.isPending}>
            Discard changes
            </Button>
        )}
        </Stack>
    </Stack>
    )
}