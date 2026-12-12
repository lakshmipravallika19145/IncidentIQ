import { Badge } from '@/components/ui/badge'
import type { IncidentStatus, ServiceStatus, Severity } from '@/lib/types'

const serviceVariant: Record<ServiceStatus, 'success' | 'warning' | 'danger' | 'muted' | 'default'> = {
  Healthy: 'success', Degraded: 'warning', Down: 'danger', Paused: 'muted', Unknown: 'default',
}
const dot: Record<ServiceStatus, string> = {
  Healthy: 'bg-emerald-400', Degraded: 'bg-amber-400', Down: 'bg-red-400 animate-pulse', Paused: 'bg-zinc-500', Unknown: 'bg-zinc-400',
}

export function ServiceStatusBadge({ status }: { status: ServiceStatus }) {
  return <Badge variant={serviceVariant[status]}><span className={`h-1.5 w-1.5 rounded-full ${dot[status]}`} />{status}</Badge>
}

export function SeverityBadge({ severity }: { severity: Severity }) {
  const v = severity === 'Critical' ? 'danger' : severity === 'High' ? 'warning' : severity === 'Medium' ? 'info' : 'muted'
  return <Badge variant={v}>{severity}</Badge>
}

export function IncidentStatusBadge({ status }: { status: IncidentStatus }) {
  const v = status === 'Resolved' || status === 'Closed' ? 'success' : status === 'Open' ? 'danger' : 'info'
  return <Badge variant={v}>{status}</Badge>
}
