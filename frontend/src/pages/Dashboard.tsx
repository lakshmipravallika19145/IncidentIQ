import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { Area, AreaChart, Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { api } from '@/lib/api'
import { useProject } from '@/lib/project'
import { fmtClock, pct } from '@/lib/format'
import type { Summary } from '@/lib/types'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Empty, ErrorNote, PageHeader, PageLoading, Stat } from '@/components/ui/misc'
import { ServiceStatusBadge } from '@/components/StatusBadge'

const tooltipStyle = { background: '#18181b', border: '1px solid #27272a', borderRadius: 8, fontSize: 12 }

export default function Dashboard() {
  const { projectId, project, loading } = useProject()
  const { data, error, isLoading } = useQuery({
    queryKey: ['dashboard', projectId],
    queryFn: () => api<Summary>(`/projects/${projectId}/dashboard`),
    enabled: !!projectId,
    refetchInterval: 15000,
  })

  if (loading) return <PageLoading />
  if (!projectId) return <Empty title="Create your first project" hint="Projects group the services you monitor. Use the “+ Project” button above, or try the Demo lab for a ready-made setup." />
  if (isLoading) return <PageLoading />
  if (error) return <ErrorNote error={error} />
  if (!data) return null

  const series = data.series.map(p => ({ ...p, label: fmtClock(p.time), ok: p.checks - p.failed }))
  const healthy = data.services > 0 && data.down === 0 && data.degraded === 0

  return (
    <>
      <PageHeader title={project?.name ?? 'Dashboard'} description="Live health of every monitored service over the last 24 hours." />
      <div className="grid grid-cols-2 gap-4 lg:grid-cols-6">
        <Stat label="Services" value={data.services} sub={`${data.healthy} healthy · ${data.degraded} degraded · ${data.down} down`} tone={healthy ? 'good' : undefined} />
        <Stat label="Open incidents" value={data.openIncidents} tone={data.openIncidents ? 'bad' : 'good'} />
        <Stat label="Uptime (24h)" value={data.checksLast24h ? pct(data.uptime24h) : '—'} tone={data.checksLast24h && data.uptime24h < 99 ? 'warn' : undefined} />
        <Stat label="Error rate" value={data.checksLast24h ? pct(data.errorRate24h) : '—'} />
        <Stat label="Avg latency" value={data.checksLast24h ? `${Math.round(data.avgResponseMs24h)} ms` : '—'} />
        <Stat label="MTTR (30d)" value={data.mttrMinutes30d != null ? `${data.mttrMinutes30d} min` : '—'} />
      </div>

      <div className="mt-6 grid gap-4 lg:grid-cols-2">
        <Card>
          <CardHeader><CardTitle>Average response time (ms)</CardTitle></CardHeader>
          <CardContent className="h-64">
            {series.length === 0 ? <p className="text-sm text-muted-foreground">No checks recorded yet.</p> : (
              <ResponsiveContainer width="100%" height="100%">
                <AreaChart data={series}>
                  <defs><linearGradient id="lat" x1="0" y1="0" x2="0" y2="1"><stop offset="5%" stopColor="#2dd4bf" stopOpacity={0.4} /><stop offset="95%" stopColor="#2dd4bf" stopOpacity={0} /></linearGradient></defs>
                  <CartesianGrid stroke="#27272a" vertical={false} />
                  <XAxis dataKey="label" stroke="#71717a" fontSize={11} />
                  <YAxis stroke="#71717a" fontSize={11} width={40} />
                  <Tooltip contentStyle={tooltipStyle} />
                  <Area dataKey="avgResponseMs" name="Avg ms" stroke="#2dd4bf" fill="url(#lat)" />
                </AreaChart>
              </ResponsiveContainer>
            )}
          </CardContent>
        </Card>
        <Card>
          <CardHeader><CardTitle>Checks per hour (successful vs failed)</CardTitle></CardHeader>
          <CardContent className="h-64">
            {series.length === 0 ? <p className="text-sm text-muted-foreground">No checks recorded yet.</p> : (
              <ResponsiveContainer width="100%" height="100%">
                <BarChart data={series}>
                  <CartesianGrid stroke="#27272a" vertical={false} />
                  <XAxis dataKey="label" stroke="#71717a" fontSize={11} />
                  <YAxis stroke="#71717a" fontSize={11} width={40} />
                  <Tooltip contentStyle={tooltipStyle} />
                  <Bar dataKey="ok" name="Successful" stackId="a" fill="#34d399" />
                  <Bar dataKey="failed" name="Failed" stackId="a" fill="#f87171" />
                </BarChart>
              </ResponsiveContainer>
            )}
          </CardContent>
        </Card>
      </div>

      <Card className="mt-4">
        <CardHeader><CardTitle>Service health</CardTitle></CardHeader>
        <CardContent>
          {data.perService.length === 0 ? <p className="text-sm text-muted-foreground">No services yet. <Link className="text-primary" to="/services">Register one</Link>.</p> : (
            <div className="divide-y">
              {data.perService.map(s => (
                <Link key={s.serviceId} to={`/services/${s.serviceId}`} className="grid grid-cols-[1fr_auto] items-center gap-4 py-3 hover:bg-accent/40 sm:grid-cols-[1fr_140px_120px_100px]">
                  <span className="font-medium">{s.name}</span>
                  <span className="hidden sm:block"><ServiceStatusBadge status={s.status} /></span>
                  <span className="hidden text-sm tabular-nums text-muted-foreground sm:block">{s.checks ? `${pct(s.uptimePercent)} uptime` : 'no data'}</span>
                  <span className="text-right text-sm tabular-nums text-muted-foreground">{s.checks ? `${Math.round(s.avgResponseMs)} ms` : ''}</span>
                </Link>
              ))}
            </div>
          )}
        </CardContent>
      </Card>
    </>
  )
}
