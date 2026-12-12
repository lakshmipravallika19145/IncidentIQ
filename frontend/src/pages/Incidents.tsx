import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { GitMerge } from 'lucide-react'
import { api } from '@/lib/api'
import { useProject } from '@/lib/project'
import { fmtAgo, fmtDuration } from '@/lib/format'
import type { Incident } from '@/lib/types'
import { Badge } from '@/components/ui/badge'
import { Input } from '@/components/ui/input'
import { Empty, ErrorNote, PageHeader, PageLoading } from '@/components/ui/misc'
import { IncidentStatusBadge, SeverityBadge } from '@/components/StatusBadge'

const tabs = [{ k: 'active', l: 'Active', q: '?active=true' }, { k: 'resolved', l: 'Resolved', q: '?active=false' }, { k: 'all', l: 'All', q: '' }]

export default function Incidents() {
  const { projectId } = useProject()
  const [tab, setTab] = useState('active')
  const [search, setSearch] = useState('')
  const q = tabs.find(t => t.k === tab)!.q
  const { data = [], isLoading, error } = useQuery({
    queryKey: ['incidents', projectId, tab], queryFn: () => api<Incident[]>(`/projects/${projectId}/incidents${q}`), enabled: !!projectId, refetchInterval: 15000,
  })
  if (!projectId) return <Empty title="Select or create a project first" />
  const shown = data.filter(i => (i.title + i.serviceName + (i.assigneeName ?? '')).toLowerCase().includes(search.toLowerCase()))

  return (
    <>
      <PageHeader title="Incidents" description="Detected automatically from failed or slow health checks, correlated through service dependencies." />
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <div className="flex gap-1 rounded-md bg-secondary p-1">
          {tabs.map(t => <button key={t.k} onClick={() => setTab(t.k)} className={`rounded px-3 py-1 text-sm cursor-pointer ${tab === t.k ? 'bg-background font-medium' : 'text-muted-foreground'}`}>{t.l}</button>)}
        </div>
        <Input className="max-w-xs" placeholder="Filter incidents…" value={search} onChange={e => setSearch(e.target.value)} />
      </div>
      <ErrorNote error={error} />
      {isLoading ? <PageLoading /> : shown.length === 0 ? (
        <Empty title={tab === 'active' ? 'No active incidents' : 'Nothing to show'} hint="Incidents open automatically when a service fails its configured number of consecutive checks." />
      ) : (
        <div className="space-y-2">
          {shown.map(i => (
            <Link key={i.id} to={`/incidents/${i.id}`} className="flex flex-wrap items-center gap-3 rounded-lg border bg-card p-4 hover:border-primary/40">
              <SeverityBadge severity={i.severity} />
              <IncidentStatusBadge status={i.status} />
              <div className="min-w-0 flex-1">
                <p className="truncate font-medium">{i.title}</p>
                <p className="text-xs text-muted-foreground">{i.serviceName} · started {fmtAgo(i.startedAt)} · {i.resolvedAt ? `lasted ${fmtDuration(i.startedAt, i.resolvedAt)}` : `ongoing ${fmtDuration(i.startedAt)}`}</p>
              </div>
              {i.parentIncidentId && <Badge variant="info"><GitMerge size={12} />Downstream</Badge>}
              {i.childCount > 0 && <Badge variant="warning">{i.childCount} affected</Badge>}
              <span className="text-xs text-muted-foreground">{i.assigneeName ?? 'Unassigned'}</span>
            </Link>
          ))}
        </div>
      )}
    </>
  )
}
