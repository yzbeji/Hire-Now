import { Button } from '@mui/material'
import { useCurrentUser } from '../auth/useCurrentUser'
import { useFollowMutation, useIsFollowing } from './useFollow'

export function FollowButton({ sellerId }: { sellerId: string }) {
  const { data: currentUser } = useCurrentUser()
  const isBuyer = currentUser?.roles.includes('Buyer')
  const isFollowing = useIsFollowing(sellerId)
  const followMutation = useFollowMutation(sellerId)

  if (!currentUser || !isBuyer) {
    return null
  }

  return (
    <Button
      type="button"
      variant="contained"
      disabled={followMutation.isPending}
      onClick={() => followMutation.mutate()}
    >
      {isFollowing ? 'Unfollow' : 'Follow'}
    </Button>
  )
}
