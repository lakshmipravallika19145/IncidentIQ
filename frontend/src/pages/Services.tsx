import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Pause, Pencil, Play, Plus, RefreshCw, Trash2 } from 'lucide-react'
import { api } from '@/lib/api'
import { useProject } from '@/lib/project'
import { fmtAgo } from '@/lib/format'
import type { Service } from '@/lib/types'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Empty, ErrorNote, PageHeader, PageLoading } from '@/components/ui/misc'
import { ServiceStatusBadge } from '@/components/StatusBadge'
import { ServiceFormModal } from '@/components/ServiceFormModal'

export default function Services() {
  const { projectId, canEdit } = useProject()
  const qc = useQueryClient()
  const [editing, setEditing] = useState<Service | null>(null)
  const [open, setOpen] = useState(false)
  const key = ['services', projectId]
  const { data: services = [], isLoading, error } = useQuery({
    queryKey: key, queryFn: () => api<Service[]>(`/projects/${projectId}/services`), enabled: !!projectId, refetchInterval: 15000,
  })
  const invalidate = () => { for (const k of ['services', 'dashboard', 'graph', 'incidents']) qc.invalidateQueries({ queryKey: [k, projectId] }) }

  const check = useMutation({ mutationFn: (id: string) => api(`/projects/${projectId}/services/${id}/check`, { method: 'POST' }), onSuccess: invalidate })
  const toggle = useMutation({
    mutationFn: (s: Service) => api(`/projects/${projectId}/services/${s.id}/monitoring`, { method: 'PATCH', body: { enabled: !s.isEnabled } }),
    onSuccess: invalidate,
  })
  const remove = useMutation({ mutationFn: (id: string) => api(`/projects/${projectId}/services/${id}`, { method: 'DELETE' }), onSuccess: invalidate })

  if (!projectId) return <Empty title="Select or create a project first" />
  if (isLoading) return <PageLoading />
  const names = Object.fromEntries(services.map(s => [s.id, s.name]))

  return (
    <>
      <PageHeader title="Services" description="Registered endpoints, checked by background workers."
        actions={canEdit && <Button onClick={() => { setEditing(null); setOpen(true) }}><Plus size={14} />Register service</Button>} />
      <div className="mb-4 space-y-2"><ErrorNote error={error ?? check.error ?? toggle.error ?? remove.error} /></div>

      {services.length === 0 ? (
        <Empty title="No services yet" hint="Register an HTTP health endpoint to start monitoring it." />
      ) : (
        <div className="grid gap-4">
          {services.map(s => (
            <Card key={s.id} className="p-5">
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div className="min-w-0">
                  <div className="flex flex-wrap items-center gap-3">
                    <Link to={`/services/${s.id}`} className="text-base font-semibold hover:text-primary">{s.name}</Link>
                    <ServiceStatusBadge status={s.status} />
                  </div>
                  <p className="mt-1 truncate text-sm text-muted-foreground">{s.method} {s.url}</p>
                  <p className="mt-2 text-xs text-muted-foreground">
                    every {s.intervalSeconds}s · timeout {s.timeoutSeconds}s · expects {s.expectedStatusCode} · slow &gt; {s.latencyThresholdMs} ms · last check {fmtAgo(s.lastCheckAt)}
                    {s.lastResponseTimeMs != null && ` (${s.lastStatusCode ?? 'no response'}, ${s.lastResponseTimeMs} ms)`}
                  </p>
                  {s.dependsOn.length > 0 && <p className="mt-1 text-xs text-muted-foreground">Depends on: {s.dependsOn.map(d => names[d] ?? '…').join(', ')}</p>}
                </div>
                {canEdit && (
                  <div className="flex flex-wrap gap-2">
                    <Button size="sm" variant="outline" disabled={check.isPending && check.variables === s.id} onClick={() => check.mutate(s.id)}><RefreshCw size={13} />Check now</Button>
                    <Button size="sm" variant="outline" onClick={() => toggle.mutate(s)}>{s.isEnabled ? <><Pause size={13} />Pause</> : <><Play size={13} />Resume</>}</Button>
                    <Button size="sm" variant="outline" onClick={() => { setEditing(s); setOpen(true) }}><Pencil size={13} />Edit</Button>
                    <Button size="sm" variant="destructive" onClick={() => { if (confirm(`Delete service "${s.name}" and all its history?`)) remove.mutate(s.id) }}><Trash2 size={13} /></Button>
                  </div>
                )}
              </div>
            </Card>
          ))}
        </div>
      )}
      {projectId && <ServiceFormModal open={open} onClose={() => setOpen(false)} projectId={projectId} service={editing} services={services} />}
    </>
  )
}
