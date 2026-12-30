import {
  Alert,
  Button,
  Paper,
  Rating,
  Stack,
  TextField,
  Typography,
} from '@mui/material'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { apiPost, apiPut } from '../../api/client'
import { problemOf, type OrderReview } from '../orders/useOrders'

type Props = { orderId: number; review: OrderReview; isSeller: boolean }

export function ReviewForm({ orderId, review, isSeller }: Props) {
  const [stars, setStars] = useState(review.stars)
  const [comment, setComment] = useState(review.comment ?? '')
  const queryClient = useQueryClient()
  const path = `/me/orders/${orderId}/review`
  const save = useMutation({
    mutationFn: () =>
      review.canEdit
        ? apiPut<void>(path, { stars, comment })
        : apiPost(path, { stars, comment }),
    onSuccess: async () => {
      const keys = isSeller
        ? ['orders', 'seller-requests', 'client-reviews']
        : ['orders', 'services', 'sellers']
      await Promise.all(
        keys.map((key) => queryClient.invalidateQueries({ queryKey: [key] })),
      )
      if (!isSeller) {
        await queryClient.invalidateQueries({
          queryKey: ['me', 'saved-listings'],
        })
        await queryClient.invalidateQueries({
          queryKey: ['me', 'following', 'feed'],
        })
      }
    },
  })

  if (!review.canCreate && !review.canEdit && review.stars == null) {
    return <Typography>The 30-day review window has closed.</Typography>
  }

  return (
    <Paper variant="outlined" sx={{ p: 2 }}>
      <Stack spacing={1.5} alignItems="flex-start">
        <Typography variant="h6" component="h2">
          {isSeller ? 'Your review of the buyer' : 'Your service review'}
        </Typography>
        <Typography variant="body2" color="text.secondary">
          {isSeller
            ? 'Visible to sellers and this buyer.'
            : 'Public on the service and seller pages.'}
        </Typography>
        {review.canCreate || review.canEdit ? (
          <>
            <Rating
              name="review-stars"
              value={stars}
              disabled={save.isPending}
              onChange={(_, value) => {
                save.reset()
                setStars(value)
              }}
            />
            <TextField
              fullWidth
              multiline
              minRows={2}
              label="Comment"
              value={comment}
              disabled={save.isPending}
              onChange={(event) => {
                save.reset()
                setComment(event.target.value)
              }}
              slotProps={{ htmlInput: { maxLength: 1000 } }}
              helperText={
                review.canEdit
                  ? 'You can edit your review for 7 days after posting.'
                  : undefined
              }
            />
            <Button
              variant="contained"
              disabled={!stars || !comment.trim() || save.isPending}
              onClick={() => save.mutate()}
            >
              {review.canEdit ? 'Save changes' : 'Post review'}
            </Button>
          </>
        ) : (
          <>
            <Rating readOnly value={review.stars} />
            <Typography
              sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}
            >
              {review.comment}
            </Typography>
          </>
        )}
        {save.isError && (
          <Alert severity="error">
            {problemOf(save.error).detail ?? 'Could not save your review.'}
          </Alert>
        )}
        {save.isSuccess && <Alert severity="success">Review saved.</Alert>}
      </Stack>
    </Paper>
  )
}
