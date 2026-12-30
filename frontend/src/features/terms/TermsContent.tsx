import { Box } from '@mui/material'
import Markdown from 'react-markdown'

export function TermsContent({ markdown }: { markdown: string }) {
    return (
    <Box
        sx={{
        overflowWrap: 'anywhere',
        '& h1, & h2, & h3': { mt: 2, mb: 1, fontSize: '1.15rem' },
        '& p, & ul, & ol': { my: 1 },
        '& a': { color: 'primary.main' },
        }}
    >
        <Markdown
        components={{
            a: ({ node, ...props }) => {
                void node
                return (<a {...props} target="_blank" rel="noopener noreferrer" />)
            },
        }}
        >
        {markdown}
        </Markdown>
    </Box>
    )
}