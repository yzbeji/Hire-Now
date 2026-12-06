import { Box, Link as MuiLink, Typography } from '@mui/material'
import { Link } from 'react-router'

export function Footer() {
    return (
    <Box component="footer" sx={{ mt: 6, py: 3, borderTop: 1, borderColor: 'divider' }}>
        <Typography variant="body2" color="text.secondary">
        <MuiLink component={Link} to="/terms">
            Terms of Service
        </MuiLink>
        </Typography>
    </Box>
    )
}