import {
    Alert,
    Box,
    Button,
    CircularProgress,
    Link as MuiLink,
    Stack,
    Typography,
} from '@mui/material'
import { Link } from 'react-router'
import { MiniSellerProfile } from '../features/services/MiniSellerProfile'
import { ServiceCard } from '../features/services/ServiceCard'
import { useFollowingFeed, useFollowingFeedUsers } from '../features/services/useFollow'

export function FeedServicesPage() {
    const feedServices = useFollowingFeed()
    const feedUsers = useFollowingFeedUsers()

    return (
        <Stack spacing={3} sx={{ maxWidth: 960 }}>
            <Typography variant="h3" component="h1">
                Following feed
            </Typography>
            {feedServices.isPending && (
                <CircularProgress aria-label="Loading following feed" />
            )}
            {feedServices.isError && (
                <Alert
                    severity="error"
                    action={
                        <Button
                            color="inherit"
                            size="small"
                            disabled={feedServices.isFetching}
                            onClick={() => void feedServices.refetch()}
                        >
                            Retry
                        </Button>
                    }
                >
                    Feed services couldn&apos;t be loaded.
                </Alert>
            )}
            {feedServices.data?.length === 0 && (
                <Alert severity="info">
                    No published services from providers you follow yet.{' '}
                    <MuiLink component={Link} to="/services">
                        Browse services
                    </MuiLink>
                </Alert>
            )}
            <Stack
                component="ul" display="grid"
                gridTemplateColumns="0.5fr 1fr 1fr"
                gap={0}
                sx={{ listStyle: 'none', p: 0, m: 0 }}
            >
        {/* section for users */}
                <div style={{ gridColumn: '1 / 2' }}>
                    {feedUsers.data?.map((user) => (
                        <Stack component="li" key={user.userId} spacing={1}>
                            <MiniSellerProfile user={user} />
                        </Stack>
                    ))}
                </div>
        {/* section for services */}
            <Box gridColumn="2 / 4" component="ul"
                display="grid"
                gridTemplateColumns="1fr 1fr"
                gap={2}>
                {feedServices.data?.map((service) => (
                    <Stack component="li" key={service.id} spacing={1}>
                        <ServiceCard service={service} headingLevel="h2" />
                    </Stack>
                ))}
            </Box>
            </Stack>
        </Stack>
    )
}
