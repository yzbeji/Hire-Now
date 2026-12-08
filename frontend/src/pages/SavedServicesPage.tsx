import { Alert, Button, CircularProgress, Stack, Typography } from '@mui/material'
import { ServiceCard } from '../features/services/ServiceCard'
import {
  useSavedServices,
  useToggleSavedListing,
  type SavedService,
} from '../features/services/useServices'


export function SavedServicesPage() {
  const savedServices = useSavedServices()

  return (
    <Stack spacing={3}>
      <Typography variant="h4" component="h1">
        Saved Services
      </Typography>
      {savedServices.isPending && <CircularProgress aria-label="Loading saved services" />}
        {savedServices.isError && (
        <Alert severity="error">Saved services couldn't be loaded. Try again.</Alert>
        )}
      {savedServices.data?.length === 0 && (
        <Typography color="text.secondary">You haven't saved any services yet.</Typography>
        )}
        <Stack
            component="ul" display="grid"
            gridTemplateColumns="1fr 1fr 1fr"
            gap={2}>
        {savedServices.data?.map((s) => (
          <SavedServiceItem key={s.id} service={s} />
        ))}
        </Stack>
    </Stack>
    )
}

function SavedServiceItem({ service }: { service: SavedService }) {
  const removeSavedListing = useToggleSavedListing(service.id)

  return (
    <Stack component="li" sx={{ position: 'relative' }}>
      {!service.isAvailable && (
        <Alert
          severity="warning"
          sx={{
            position: 'absolute',
            top: 8,
            left: 8,
            right: 8,
            zIndex: 1,
          }}
        >
          This service is no longer available.
          <br />
          <Button
            disabled={removeSavedListing.isPending}
            onClick={() => removeSavedListing.mutate(true)}
            variant="contained"
            color="primary"
            size="small"
          >
            Remove
          </Button>
          {removeSavedListing.isError && (
            <Typography role="alert" variant="body2">
              Couldn&apos;t remove this service. Try again.
            </Typography>
          )}
        </Alert>
      )}
      <ServiceCard service={service} />
    </Stack>
  )
}