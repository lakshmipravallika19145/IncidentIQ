import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ArrowLeft, Download, Sparkles } from 'lucide-react'
import { api, download } from '@/lib/api'
import { useProject } from '@/lib/project'
import { fmtDuration, fmtTime } from '@/lib/format'
import type { IncidentDetail as Detail, IncidentReport, IncidentStatus, Member } from '@/lib/types'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Label, Select, Textarea } from '@/components/ui/input'
import { ErrorNote, PageLoading } from '@/components/ui/misc'
import { IncidentStatusBadge, SeverityBadge } from '@/components/StatusBadge'
import { Markdown } from '@/components/Markdown'

const next: Record<IncidentStatus, IncidentStatus[]> = {
  Open: ['Acknowledged', 'Investigating', 'Resolved'],
  Acknowledged: ['Investigating', 'Resolved'],
  Investigating: ['Acknowledged', 'Resolved'],
  Resolved: ['Investigating', 'Closed'],
  Closed: [],
}

export default function IncidentDetail() {
  const { incidentId } = useParams()
  const { projectId, canEdit } = useProject()
  const qc = useQueryClient()
  const base = `/projects/${projectId}/incidents/${incidentId}`
  const key = ['incident', projectId, incidentId]
  const [rootCause, setRootCause] = useState('')

  const { data, isLoading, error } = useQuery({ queryKey: key, queryFn: () => api<Detail>(base), enabled: !!projectId, refetchInterval: 10000 })
  const members = useQuery({ queryKey: ['members', projectId], queryFn: () => api<Member[]>(`/projects/${projectId}/members`), enabled: !!projectId })
  useEffect(() => { if (data) setRootCause(data.incident.rootCause ?? '') }, [data?.incident.id, data?.incident.rootCause]) // eslint-disable-line react-hooks/exhaustive-deps

  const refresh = () => { qc.invalidateQueries({ queryKey: key }); qc.invalidateQueries({ queryKey: ['incidents', projectId] }); qc.invalidateQueries({ queryKey: ['dashboard', projectId] }) }
  const update = useMutation({ mutationFn: (body: object) => api(base, { method: 'PATCH', body }), onSuccess: refresh })
  const investigate = useMutation({ mutationFn: () => api<IncidentReport>(`${base}/investigate`, { method: 'POST' }), onSuccess: refresh })
  const downloadReport = useMutation({ mutationFn: () => download(`${base}/report`, 'incident-report.md') })

  if (isLoading) return <PageLoading />
  if (error) return <ErrorNote error={error} />
  if (!data) return null
  const { incident: i, events, parent, children, reports } = data
  const assignable = (members.data ?? []).filter(m => m.role !== 'Viewer')

  return (
    <>
      <Link to="/incidents" className="mb-4 inline-flex items-center gap-1 text-sm text-muted-foreground hover:text-foreground"><ArrowLeft size={14} />Incidents</Link>
      <div className="mb-6 flex flex-wrap items-start justify-between gap-3">
        <div>
          <div className="flex flex-wrap items-center gap-2"><SeverityBadge severity={i.severity} /><IncidentStatusBadge status={i.status} /></div>
          <h1 className="mt-2 text-2xl font-semibold">{i.title}</h1>
          <p className="mt-1 text-sm text-muted-foreground">
            <Link className="text-primary" to={`/services/${i.serviceId}`}>{i.serviceName}</Link> · started {fmtTime(i.startedAt)} · {i.resolvedAt ? `resolved after ${fmtDuration(i.startedAt, i.resolvedAt)}` : `ongoing for ${fmtDuration(i.startedAt)}`}
          </p>
          {i.detectionReason && <p className="mt-1 text-xs text-muted-foreground">Detection: {i.detectionReason}</p>}
        </div>
        <div className="flex flex-wrap gap-2">
          {canEdit && <Button variant="outline" disabled={investigate.isPending} onClick={() => investigate.mutate()}><Sparkles size={14} />{investigate.isPending ? 'Investigating…' : 'Run AI investigation'}</Button>}
          <Button variant="outline" disabled={downloadReport.isPending} onClick={() => downloadReport.mutate()}><Download size={14} />Download report</Button>
        </div>
      </div>
      <div className="mb-4 space-y-2"><ErrorNote error={update.error ?? investigate.error ?? downloadReport.error} /></div>

      {(parent || children.length > 0) && (
        <Card className="mb-4 border-sky-500/30">
          <CardHeader><CardTitle>Correlated incidents</CardTitle></CardHeader>
          <CardContent className="space-y-2 text-sm">
            {parent && <p>Likely a downstream effect of <Link className="text-primary" to={`/incidents/${parent.id}`}>{parent.title}</Link> ({parent.serviceName}).</p>}
            {children.length > 0 && <div><p className="mb-1 text-muted-foreground">Services affected downstream:</p>
              <div className="flex flex-wrap gap-2">{children.map(c => <Link key={c.id} to={`/incidents/${c.id}`}><Badge variant="warning">{c.serviceName}</Badge></Link>)}</div></div>}
          </CardContent>
        </Card>
      )}

      <div className="grid gap-4 lg:grid-cols-3">
        <div className="space-y-4 lg:col-span-1">
          <Card>
            <CardHeader><CardTitle>Workflow</CardTitle></CardHeader>
            <CardContent className="space-y-4">
              <div>
                <Label>Move to</Label>
                <div className="flex flex-wrap gap-2">
                  {next[i.status].length === 0 && <span className="text-sm text-muted-foreground">Closed incidents are final.</span>}
                  {next[i.status].map(s => <Button key={s} size="sm" variant="outline" disabled={!canEdit || update.isPending} onClick={() => update.mutate({ status: s })}>{s}</Button>)}
                </div>
              </div>
              <div>
                <Label htmlFor="assignee">Assignee</Label>
                <Select id="assignee" disabled={!canEdit} value={i.assigneeId ?? ''}
                  onChange={e => update.mutate(e.target.value ? { assigneeId: e.target.value } : { clearAssignee: true })}>
                  <option value="">Unassigned</option>
                  {assignable.map(m => <option key={m.userId} value={m.userId}>{m.displayName || m.email}</option>)}
                </Select>
              </div>
              <div>
                <Label htmlFor="rc">Root cause (confirmed by the team)</Label>
                <Textarea id="rc" disabled={!canEdit} value={rootCause} onChange={e => setRootCause(e.target.value)} maxLength={2000} />
                {canEdit && <Button size="sm" className="mt-2" disabled={update.isPending || rootCause === (i.rootCause ?? '')} onClick={() => update.mutate({ rootCause })}>Save root cause</Button>}
              </div>
            </CardContent>
          </Card>
        </div>

        <div className="space-y-4 lg:col-span-2">
          <Card>
            <CardHeader><CardTitle>Investigation</CardTitle></CardHeader>
            <CardContent className="space-y-4">
              {reports.length === 0 && <p className="text-sm text-muted-foreground">No investigation yet. Run one to analyse recent checks, logs and correlated incidents.</p>}
              {reports.slice(0, 2).map(r => (
                <div key={r.id} className="rounded-md border p-4">
                  <div className="mb-2 flex items-center gap-2 text-xs text-muted-foreground">
                    <Badge variant={r.kind === 'ai' ? 'info' : 'muted'}>{r.kind === 'ai' ? `AI · ${r.model}` : 'Rule-based'}</Badge>{fmtTime(r.createdAt)}
                  </div>
                  <Markdown source={r.content} />
                </div>
              ))}
              {reports.length > 0 && <p className="text-xs text-muted-foreground">Automated findings are hypotheses; verify them before acting.</p>}
            </CardContent>
          </Card>
          <Card>
            <CardHeader><CardTitle>Timeline</CardTitle></CardHeader>
            <CardContent>
              <ol className="relative space-y-4 border-l pl-5">
                {events.map(e => (
                  <li key={e.id} className="text-sm">
                    <span className="absolute -left-1 mt-1.5 h-2 w-2 rounded-full bg-primary" />
                    <p>{e.message}</p>
                    <p className="text-xs text-muted-foreground">{fmtTime(e.at)} · {e.type}{e.actor ? ` · ${e.actor}` : ''}</p>
                  </li>
                ))}
              </ol>
            </CardContent>
          </Card>
        </div>
      </div>
    </>
  )
}
