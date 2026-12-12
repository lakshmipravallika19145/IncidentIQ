import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { api } from '@/lib/api'
import { useProject } from '@/lib/project'
import { fmtClock, fmtTime } from '@/lib/format'
import type { LogAnalysis, LogEntry, Paged, Service } from '@/lib/types'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Input, Select } from '@/components/ui/input'
import { Empty, ErrorNote, PageHeader } from '@/components/ui/misc'

const levelVariant = (l: string) => l === 'Critical' || l === 'Error' ? 'danger' : l === 'Warning' ? 'warning' : l === 'Debug' ? 'muted' : 'info'

export default function Logs() {
  const { projectId } = useProject()
  const [q, setQ] = useState('')
  const [applied, setApplied] = useState('')
  const [level, setLevel] = useState('')
  const [serviceId, setServiceId] = useState('')
  const [page, setPage] = useState(1)
  const base = `/projects/${projectId}`

  const services = useQuery({ queryKey: ['services', projectId], queryFn: () => api<Service[]>(`${base}/services`), enabled: !!projectId })
  const params = new URLSearchParams({ page: String(page), pageSize: '50' })
  if (applied) params.set('q', applied)
  if (level) params.set('level', level)
  if (serviceId) params.set('serviceId', serviceId)
  const logs = useQuery({ queryKey: ['logs', projectId, params.toString()], queryFn: () => api<Paged<LogEntry>>(`${base}/logs?${params}`), enabled: !!projectId, refetchInterval: 15000 })
  const analysis = useQuery({
    queryKey: ['log-analysis', projectId, serviceId],
    queryFn: () => api<LogAnalysis>(`${base}/logs/analysis?hours=24${serviceId ? `&serviceId=${serviceId}` : ''}`),
    enabled: !!projectId, refetchInterval: 30000,
  })

  if (!projectId) return <Empty title="Select or create a project first" />
  const a = analysis.data
  const byHour = (a?.byHour ?? []).map(h => ({ ...h, label: fmtClock(h.hour) }))
  const pages = logs.data ? Math.max(1, Math.ceil(logs.data.total / logs.data.pageSize)) : 1

  return (
    <>
      <PageHeader title="Logs" description="Application logs ingested with a project API key, with automatic pattern analysis." />
      <div className="mb-4 grid gap-4 lg:grid-cols-3">
        <Card className="lg:col-span-2">
          <CardHeader><CardTitle>Errors per hour (24h)</CardTitle></CardHeader>
          <CardContent className="h-48">
            {byHour.length === 0 ? <p className="text-sm text-muted-foreground">No logs in the last 24 hours.</p> : (
              <ResponsiveContainer width="100%" height="100%">
                <BarChart data={byHour}>
                  <CartesianGrid stroke="#27272a" vertical={false} />
                  <XAxis dataKey="label" stroke="#71717a" fontSize={11} />
                  <YAxis stroke="#71717a" fontSize={11} width={30} allowDecimals={false} />
                  <Tooltip contentStyle={{ background: '#18181b', border: '1px solid #27272a', borderRadius: 8, fontSize: 12 }} />
                  <Bar dataKey="total" name="All logs" fill="#3f3f46" />
                  <Bar dataKey="errors" name="Errors" fill="#f87171" />
                </BarChart>
              </ResponsiveContainer>
            )}
          </CardContent>
        </Card>
        <Card>
          <CardHeader><CardTitle>Likely causes</CardTitle></CardHeader>
          <CardContent className="space-y-2 text-sm">
            {a?.hints.length ? a.hints.map(h => <p key={h} className="text-muted-foreground">• {h}</p>) : <p className="text-muted-foreground">No known failure signatures found.</p>}
          </CardContent>
        </Card>
      </div>

      {!!a?.topPatterns.length && (
        <Card className="mb-4">
          <CardHeader><CardTitle>Top warning/error patterns</CardTitle></CardHeader>
          <CardContent className="space-y-2">
            {a.topPatterns.map(p => (
              <div key={p.pattern} className="flex items-center gap-3 rounded-md border p-3 text-sm">
                <Badge variant={levelVariant(p.level)}>{p.level}</Badge><code className="min-w-0 flex-1 truncate text-xs">{p.pattern}</code><span className="tabular-nums text-muted-foreground">×{p.count}</span>
              </div>
            ))}
          </CardContent>
        </Card>
      )}

      <form className="mb-4 flex flex-wrap gap-2" onSubmit={e => { e.preventDefault(); setApplied(q); setPage(1) }}>
        <Input className="max-w-xs" placeholder="Search messages…" value={q} onChange={e => setQ(e.target.value)} />
        <Select className="w-44" value={serviceId} onChange={e => { setServiceId(e.target.value); setPage(1) }}>
          <option value="">All services</option>{services.data?.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}
        </Select>
        <Select className="w-40" value={level} onChange={e => { setLevel(e.target.value); setPage(1) }}>
          <option value="">All levels</option>{['Debug', 'Information', 'Warning', 'Error', 'Critical'].map(l => <option key={l} value={l}>{l}+</option>)}
        </Select>
        <Button type="submit" variant="outline">Search</Button>
      </form>
      <ErrorNote error={logs.error} />

      {logs.data?.items.length === 0 ? (
        <Empty title="No logs yet" hint="Create an API key in Project settings, then POST logs to /api/ingest/logs with the X-API-Key header." />
      ) : (
        <Card className="overflow-hidden">
          <table className="w-full text-sm">
            <tbody>
              {logs.data?.items.map(l => (
                <tr key={l.id} className="border-b last:border-0 align-top">
                  <td className="whitespace-nowrap px-4 py-2 text-xs text-muted-foreground">{fmtTime(l.timestamp)}</td>
                  <td className="px-2 py-2"><Badge variant={levelVariant(l.level)}>{l.level}</Badge></td>
                  <td className="px-2 py-2 text-xs text-muted-foreground">{l.serviceName ?? '—'}</td>
                  <td className="w-full px-2 py-2"><pre className="whitespace-pre-wrap break-words text-xs">{l.message}</pre></td>
                </tr>
              ))}
            </tbody>
          </table>
        </Card>
      )}
      {logs.data && logs.data.total > logs.data.pageSize && (
        <div className="mt-4 flex items-center justify-center gap-3 text-sm">
          <Button size="sm" variant="outline" disabled={page <= 1} onClick={() => setPage(p => p - 1)}>Previous</Button>
          <span className="text-muted-foreground">Page {page} of {pages} · {logs.data.total} logs</span>
          <Button size="sm" variant="outline" disabled={page >= pages} onClick={() => setPage(p => p + 1)}>Next</Button>
        </div>
      )}
    </>
  )
}
