import { Avatar, Link as MuiLink, Stack, Typography } from '@mui/material'
import { Link } from 'react-router'
import type { FollowingFeedUsers } from './useFollow'
import { canary } from '../../theme'

export function MiniSellerProfile({ user }: { user: FollowingFeedUsers }) {
  const displayName = user.displayName.trim() || 'Service provider'

  return (
    <MuiLink
      component={Link}
      to={`/sellers/${encodeURIComponent(user.userId)}`}
      color="inherit"
      underline="hover"
      sx={{ display: 'inline-flex', maxWidth: '100%', backgroundColor: canary, p: 0.5, borderRadius: 1,
        padding: 0.5, ml: 0, mr: 0, textDecoration: 'none', '&:hover': { backgroundColor: 'action.hover' }
       }}
    >
      <Stack direction="row" spacing={1.5} sx={{ alignItems: 'center' }}>
        <Avatar
          src={user.profilePhoto || undefined}
          alt=""
          sx={{ width: 40, height: 40, flexShrink: 0 }}
        >
          {displayName.charAt(0).toLocaleUpperCase()}
        </Avatar>
        <Typography
          variant="body2"
          sx={{ fontWeight: 700, overflowWrap: 'anywhere' }}
        >
          {displayName}
        </Typography>
      </Stack>
    </MuiLink>
  )
}
