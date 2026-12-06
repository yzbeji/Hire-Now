import { Alert, CircularProgress, Stack, TextField, Typography } from '@mui/material'
import { useState } from 'react'
import { ServiceCard } from '../features/services/ServiceCard'
import { useServices } from '../features/services/useServices'

export function ServicesPage() {
    const [search, setSearch] = useState('')
    const services = useServices({ search })

    return (
    <Stack spacing={3}>
        <Typography variant="h4" component="h1">
        Browse services
        </Typography>
        <TextField
        label="Search services"
        value={search}
        onChange={(e) => setSearch(e.target.value)}
        sx={{ maxWidth: 420 }}
        />
        {services.isPending && <CircularProgress aria-label="Loading services" />}
        {services.isError && (
        <Alert severity="error">Services couldn't be loaded. Try again.</Alert>
        )}
        {services.data?.length === 0 && (
        <Typography color="text.secondary">No services match your search.</Typography>
        )}
        <Stack component="ul" spacing={2} sx={{ listStyle: 'none', p: 0, m: 0 }}>
        {services.data?.map((s) => (
            <li key={s.id}>
            <ServiceCard service={s} />
            </li>
        ))}
        </Stack>
    </Stack>
    )
}