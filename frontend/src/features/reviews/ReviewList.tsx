import { Alert, Rating, Stack, Typography } from '@mui/material'
import { useQuery } from '@tanstack/react-query'
import { apiGet } from '../../api/client'
import { useAuth } from '../auth/useAuth'
import { useCurrentUser } from '../auth/useCurrentUser'

export type Review = {
  authorName: string
  createdAt: string
  stars: number
  comment: string
}

export function ReviewList({
  reviews,
  title = 'Reviews',
}: {
  reviews?: Review[]
  title?: string
}) {
  if (!reviews?.length) {
    return null
  }

  return (
    <Stack spacing={2}>
      <Typography variant="h6" component="h2">
        {title}
      </Typography>
      {reviews.map((review, index) => (
        <Stack key={index} sx={{ overflowWrap: 'anywhere' }}>
          <Typography variant="subtitle2">
            {review.authorName} ·{' '}
            {new Date(review.createdAt).toLocaleDateString()}
          </Typography>
          <Rating readOnly size="small" value={review.stars} />
          <Typography sx={{ whiteSpace: 'pre-wrap' }}>
            {review.comment}
          </Typography>
        </Stack>
      ))}
    </Stack>
  )
}

export function ClientReviews({ buyerId }: { buyerId: string }) {
  const { data: viewer } = useCurrentUser()
  const { isAuthenticated } = useAuth()
  const allowed =
    isAuthenticated && (viewer?.id === buyerId || viewer?.roles.includes('Seller'))
  const reviews = useQuery({
    queryKey: ['client-reviews', viewer?.id, buyerId],
    queryFn: () =>
      apiGet<Review[]>(`/buyers/${encodeURIComponent(buyerId)}/reviews`),
    enabled: !!allowed,
  })

  if (!allowed) {
    return null
  }
  if (reviews.isError) {
    return <Alert severity="error">Could not load client reviews.</Alert>
  }
  return <ReviewList reviews={reviews.data} title="Client reviews" />
}
