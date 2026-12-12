import { useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { Area, AreaChart, CartesianGrid, ReferenceLine, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { ArrowLeft } from 'lucide-react'
import { api } from '@/lib/api'
import { useProject } from '@/lib/project'
import { fmtClock, fmtTime, pct } from '@/lib/format'
import type { Check, Incident, Service, ServiceMetricsResponse } from '@/lib/types'
import { Badge } from '@/components/ui/badge'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { ErrorNote, PageLoading, Stat } from '@/components/ui/misc'
import { IncidentStatusBadge, ServiceStatusBadge, SeverityBadge } from '@/components/StatusBadge'

const ranges = [{ h: 1, l: '1h' }, { h: 6, l: '6h' }, { h: 24, l: '24h' }, { h: 168, l: '7d' }]

export default function ServiceDetail() {
  const { serviceId } = useParams()
  const { projectId } = useProject()
  const [hours, setHours] = useState(24)
  const base = `/projects/${projectId}`

  const service = useQuery({ queryKey: ['services', projectId, serviceId], queryFn: () => api<Service>(`${base}/services/${serviceId}`), enabled: !!projectId, refetchInterval: 10000 })
  const metrics = useQuery({ queryKey: ['metrics', projectId, serviceId, hours], queryFn: () => api<ServiceMetricsResponse>(`${base}/services/${serviceId}/metrics?hours=${hours}`), enabled: !!projectId, refetchInterval: 15000 })
  const checks = useQuery({ queryKey: ['checks', projectId, serviceId], queryFn: () => api<Check[]>(`${base}/services/${serviceId}/checks?hours=${hours}&limit=100`), enabled: !!projectId, refetchInterval: 10000 })
  const incidents = useQuery({ queryKey: ['incidents', projectId, 'svc', serviceId], queryFn: () => api<Incident[]>(`${base}/incidents?serviceId=${serviceId}`), enabled: !!projectId })

  if (service.isLoading) return <PageLoading />
  if (service.error) return <ErrorNote error={service.error} />
  const s = service.data
  if (!s) return null
  const m = metrics.data?.metrics
  const series = (metrics.data?.series ?? []).map(p => ({ ...p, label: fmtClock(p.time) }))

  return (
    <>
      <Link to="/services" className="mb-4 inline-flex items-center gap-1 text-sm text-muted-foreground hover:text-foreground"><ArrowLeft size={14} />Services</Link>
      <div className="mb-6 flex flex-wrap items-center justify-between gap-3">
        <div>
          <div className="flex items-center gap-3"><h1 className="text-2xl font-semibold">{s.name}</h1><ServiceStatusBadge status={s.status} /></div>
          <p className="mt-1 text-sm text-muted-foreground">{s.method} {s.url}</p>
        </div>
        <div className="flex gap-1 rounded-md bg-secondary p-1">
          {ranges.map(r => <button key={r.h} onClick={() => setHours(r.h)} className={`rounded px-3 py-1 text-xs cursor-pointer ${hours === r.h ? 'bg-background font-medium' : 'text-muted-foreground'}`}>{r.l}</button>)}
        </div>
      </div>

      <div className="grid grid-cols-2 gap-4 lg:grid-cols-5">
        <Stat label="Uptime" value={m?.totalChecks ? pct(m.uptimePercent) : '—'} tone={m && m.totalChecks && m.uptimePercent < 99 ? 'warn' : undefined} />
        <Stat label="Error rate" value={m?.totalChecks ? pct(m.errorRatePercent) : '—'} />
        <Stat label="Avg latency" value={m?.totalChecks ? `${Math.round(m.avgResponseMs)} ms` : '—'} />
        <Stat label="p95 latency" value={m?.totalChecks ? `${Math.round(m.p95ResponseMs)} ms` : '—'} />
        <Stat label="Checks" value={m?.totalChecks ?? 0} sub={m ? `${m.degradedChecks} slow` : undefined} />
      </div>

      <Card className="mt-4">
        <CardHeader><CardTitle>Response time (threshold {s.latencyThresholdMs} ms)</CardTitle></CardHeader>
        <CardContent className="h-64">
          {series.length === 0 ? <p className="text-sm text-muted-foreground">No data in this range.</p> : (
            <ResponsiveContainer width="100%" height="100%">
              <AreaChart data={series}>
                <CartesianGrid stroke="#27272a" vertical={false} />
                <XAxis dataKey="label" stroke="#71717a" fontSize={11} />
                <YAxis stroke="#71717a" fontSize={11} width={44} />
                <Tooltip contentStyle={{ background: '#18181b', border: '1px solid #27272a', borderRadius: 8, fontSize: 12 }} />
                <ReferenceLine y={s.latencyThresholdMs} stroke="#fbbf24" strokeDasharray="4 4" />
                <Area dataKey="avgResponseMs" name="Avg ms" stroke="#2dd4bf" fill="#2dd4bf22" />
              </AreaChart>
            </ResponsiveContainer>
          )}
        </CardContent>
      </Card>

      <div className="mt-4 grid gap-4 lg:grid-cols-2">
        <Card>
          <CardHeader><CardTitle>Incidents</CardTitle></CardHeader>
          <CardContent className="space-y-2">
            {incidents.data?.length === 0 && <p className="text-sm text-muted-foreground">No incidents for this service.</p>}
            {incidents.data?.map(i => (
              <Link key={i.id} to={`/incidents/${i.id}`} className="flex flex-wrap items-center gap-2 rounded-md border p-3 text-sm hover:bg-accent/40">
                <SeverityBadge severity={i.severity} /><IncidentStatusBadge status={i.status} /><span className="font-medium">{i.title}</span>
                <span className="ml-auto text-xs text-muted-foreground">{fmtTime(i.startedAt)}</span>
              </Link>
            ))}
          </CardContent>
        </Card>
        <Card>
          <CardHeader><CardTitle>Recent checks</CardTitle></CardHeader>
          <CardContent className="max-h-96 overflow-y-auto p-0">
            <table className="w-full text-sm">
              <thead className="sticky top-0 bg-card text-left text-xs text-muted-foreground"><tr><th className="px-5 py-2">Time</th><th>Status</th><th>Latency</th><th>Result</th></tr></thead>
              <tbody>
                {[...(checks.data ?? [])].reverse().map(c => (
                  <tr key={c.id} className="border-t">
                    <td className="px-5 py-2 text-xs text-muted-foreground">{fmtTime(c.checkedAt)}</td>
                    <td>{c.statusCode ?? '—'}</td>
                    <td className="tabular-nums">{c.responseTimeMs} ms</td>
                    <td>{c.success ? (c.degraded ? <Badge variant="warning">Slow</Badge> : <Badge variant="success">OK</Badge>) : <Badge variant="danger" title={c.error ?? ''}>Failed</Badge>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </CardContent>
        </Card>
      </div>
    </>
  )
}
