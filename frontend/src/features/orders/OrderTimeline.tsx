import { Step, StepLabel, Stepper, Typography } from '@mui/material'
import { formatDateTime } from './orderFormat'
import type { TimelineEntry } from './useOrders'

export function OrderTimeline({ timeline }: { timeline: TimelineEntry[] }) {
    if (timeline.length === 0) {
    return <Typography color="text.secondary">No status changes recorded.</Typography>
    }

    return (
    <Stepper orientation="vertical" activeStep={timeline.length - 1}>
        {timeline.map((entry, index) => {
        const isLast = index === timeline.length - 1
        const failed = isLast && (entry.status === 'Declined' || entry.status === 'Cancelled')
        return (
            <Step key={`${entry.status}-${entry.changedAt}`} completed>
            <StepLabel
                error={failed}
                optional={
                <Typography variant="caption">
                    {formatDateTime(entry.changedAt)} · {entry.changedByName}
                </Typography>
                }
            >
                {entry.status}
            </StepLabel>
            </Step>
        )
        })}
    </Stepper>
    )
}