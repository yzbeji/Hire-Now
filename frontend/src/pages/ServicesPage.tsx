import { Alert, Button, CircularProgress, Stack, TextField, Typography } from '@mui/material'
import { Link } from 'react-router'
import { useState } from 'react'
import { ServiceCard } from '../features/services/ServiceCard'
import { useServices } from '../features/services/useServices'
import { useCurrentUser } from '../features/auth/useCurrentUser'

export function ServicesPage() {
    const currentUser = useCurrentUser()?.data
    const [search, setSearch] = useState('')
    const services = useServices({ search })

    return (
    <Stack spacing={3}>
        <Typography variant="h4" component="h1">
        Browse services
        <br />
        {currentUser && currentUser.roles.includes('Buyer') && (
            <div>
            <Button variant="contained" color="primary" component={Link} to="/buyer/saved-services">
                View saved services
            </Button>
            <Button variant="contained" color="primary" component={Link} to="/buyer/feed" sx={{ ml: 2 }}>
                View feed
            </Button>
            </div>
        )}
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
        <Stack 
            component="ul" display="grid"
            gridTemplateColumns="1fr 1fr 1fr"
            gap={2}>
        {services.data?.map((s) => (
            <div key={s.id}>
            <ServiceCard service={s} />
            </div>
        ))}
        </Stack>
    </Stack>
    )
}