import { useEffect, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Copy, KeyRound, Trash2 } from 'lucide-react'
import { api } from '@/lib/api'
import { useProject } from '@/lib/project'
import { fmtAgo, fmtTime } from '@/lib/format'
import type { ApiKey, ApiKeyCreated, AuditEntry, Member, ProjectRole } from '@/lib/types'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Input, Label, Select, Textarea } from '@/components/ui/input'
import { Empty, ErrorNote, PageHeader } from '@/components/ui/misc'

export default function SettingsPage() {
  const { project, projectId, isOwner, canEdit } = useProject()
  const qc = useQueryClient()
  const base = `/projects/${projectId}`
  const [name, setName] = useState('')
  const [description, setDescription] = useState('')
  const [retention, setRetention] = useState(30)
  const [email, setEmail] = useState('')
  const [role, setRole] = useState<ProjectRole>('Developer')
  const [keyName, setKeyName] = useState('')
  const [newKey, setNewKey] = useState<string | null>(null)

  useEffect(() => { if (project) { setName(project.name); setDescription(project.description ?? ''); setRetention(project.retentionDays) } }, [project])

  const members = useQuery({ queryKey: ['members', projectId], queryFn: () => api<Member[]>(`${base}/members`), enabled: !!projectId })
  const keys = useQuery({ queryKey: ['apikeys', projectId], queryFn: () => api<ApiKey[]>(`${base}/api-keys`), enabled: !!projectId && canEdit })
  const audit = useQuery({ queryKey: ['audit', projectId], queryFn: () => api<AuditEntry[]>(`${base}/audit`), enabled: !!projectId && canEdit })

  const inv = (...k: string[]) => k.forEach(x => qc.invalidateQueries({ queryKey: [x, projectId] }))
  const saveProject = useMutation({ mutationFn: () => api(base, { method: 'PUT', body: { name, description, retentionDays: retention } }), onSuccess: () => { qc.invalidateQueries({ queryKey: ['projects'] }); inv('audit') } })
  const addMember = useMutation({ mutationFn: () => api(`${base}/members`, { method: 'POST', body: { email, role } }), onSuccess: () => { setEmail(''); inv('members', 'audit') } })
  const changeRole = useMutation({ mutationFn: (v: { id: string; role: string }) => api(`${base}/members/${v.id}`, { method: 'PUT', body: { role: v.role } }), onSuccess: () => inv('members') })
  const removeMember = useMutation({ mutationFn: (id: string) => api(`${base}/members/${id}`, { method: 'DELETE' }), onSuccess: () => inv('members', 'audit') })
  const createKey = useMutation({ mutationFn: () => api<ApiKeyCreated>(`${base}/api-keys`, { method: 'POST', body: { name: keyName } }), onSuccess: r => { setNewKey(r.plainTextKey); setKeyName(''); inv('apikeys', 'audit') } })
  const revokeKey = useMutation({ mutationFn: (id: string) => api(`${base}/api-keys/${id}`, { method: 'DELETE' }), onSuccess: () => inv('apikeys', 'audit') })
  const deleteProject = useMutation({ mutationFn: () => api(base, { method: 'DELETE' }), onSuccess: () => { qc.invalidateQueries({ queryKey: ['projects'] }) } })

  if (!projectId || !project) return <Empty title="Select or create a project first" />

  return (
    <>
      <PageHeader title="Project settings" description={`Your role in this project: ${project.role}`} />
      <div className="space-y-4">
        <Card>
          <CardHeader><CardTitle>General</CardTitle></CardHeader>
          <CardContent className="space-y-4">
            <div className="grid gap-4 sm:grid-cols-2">
              <div><Label htmlFor="p-name">Name</Label><Input id="p-name" disabled={!isOwner} value={name} onChange={e => setName(e.target.value)} /></div>
              <div><Label htmlFor="p-ret">Data retention (days)</Label><Input id="p-ret" type="number" min={1} max={365} disabled={!isOwner} value={retention} onChange={e => setRetention(Number(e.target.value))} /></div>
            </div>
            <div><Label htmlFor="p-desc">Description</Label><Textarea id="p-desc" disabled={!isOwner} value={description} onChange={e => setDescription(e.target.value)} /></div>
            <p className="text-xs text-muted-foreground">Health check history and logs older than the retention window are deleted automatically.</p>
            <ErrorNote error={saveProject.error} />
            {isOwner && <Button disabled={saveProject.isPending} onClick={() => saveProject.mutate()}>Save</Button>}
          </CardContent>
        </Card>

        <Card>
          <CardHeader><CardTitle>Members</CardTitle></CardHeader>
          <CardContent className="space-y-4">
            <div className="divide-y">
              {members.data?.map(m => (
                <div key={m.userId} className="flex flex-wrap items-center gap-3 py-2 text-sm">
                  <div className="min-w-0 flex-1"><p className="font-medium">{m.displayName || m.email}</p><p className="text-xs text-muted-foreground">{m.email}</p></div>
                  {isOwner ? (
                    <>
                      <Select className="w-36" value={m.role} onChange={e => changeRole.mutate({ id: m.userId, role: e.target.value })}><option>Viewer</option><option>Developer</option><option>Owner</option></Select>
                      <Button size="sm" variant="destructive" aria-label="Remove member" onClick={() => removeMember.mutate(m.userId)}><Trash2 size={13} /></Button>
                    </>
                  ) : <Badge>{m.role}</Badge>}
                </div>
              ))}
            </div>
            {isOwner && (
              <form className="flex flex-wrap items-end gap-2" onSubmit={e => { e.preventDefault(); addMember.mutate() }}>
                <div className="min-w-56 flex-1"><Label htmlFor="m-email">Add by email (user must be registered)</Label><Input id="m-email" type="email" required value={email} onChange={e => setEmail(e.target.value)} /></div>
                <div><Label htmlFor="m-role">Role</Label><Select id="m-role" className="w-36" value={role} onChange={e => setRole(e.target.value as ProjectRole)}><option>Viewer</option><option>Developer</option><option>Owner</option></Select></div>
                <Button type="submit" disabled={addMember.isPending}>Add member</Button>
              </form>
            )}
            <ErrorNote error={addMember.error ?? changeRole.error ?? removeMember.error} />
          </CardContent>
        </Card>

        {canEdit && (
          <Card>
            <CardHeader><CardTitle>API keys for log ingestion</CardTitle></CardHeader>
            <CardContent className="space-y-4">
              {newKey && (
                <div className="rounded-md border border-emerald-500/30 bg-emerald-500/10 p-4 text-sm">
                  <p className="mb-2 font-medium text-emerald-400">Copy your new key now. It will not be shown again.</p>
                  <div className="flex items-center gap-2">
                    <code className="min-w-0 flex-1 break-all rounded bg-background p-2 text-xs">{newKey}</code>
                    <Button size="sm" variant="outline" aria-label="Copy key" onClick={() => navigator.clipboard.writeText(newKey)}><Copy size={13} /></Button>
                  </div>
                </div>
              )}
              <div className="divide-y">
                {keys.data?.map(k => (
                  <div key={k.id} className="flex flex-wrap items-center gap-3 py-2 text-sm">
                    <KeyRound size={14} className="text-muted-foreground" />
                    <div className="min-w-0 flex-1"><p className="font-medium">{k.name}</p><p className="text-xs text-muted-foreground">iq_{k.prefix}_… · created {fmtTime(k.createdAt)} · last used {k.lastUsedAt ? fmtAgo(k.lastUsedAt) : 'never'}</p></div>
                    {k.revokedAt ? <Badge variant="muted">Revoked</Badge> : isOwner && <Button size="sm" variant="destructive" onClick={() => { if (confirm(`Revoke key "${k.name}"?`)) revokeKey.mutate(k.id) }}>Revoke</Button>}
                  </div>
                ))}
                {keys.data?.length === 0 && <p className="py-2 text-sm text-muted-foreground">No keys yet.</p>}
              </div>
              {isOwner && (
                <form className="flex flex-wrap items-end gap-2" onSubmit={e => { e.preventDefault(); createKey.mutate() }}>
                  <div className="min-w-56 flex-1"><Label htmlFor="k-name">New key name</Label><Input id="k-name" required minLength={2} value={keyName} onChange={e => setKeyName(e.target.value)} placeholder="e.g. payment-service production" /></div>
                  <Button type="submit" disabled={createKey.isPending}>Create key</Button>
                </form>
              )}
              <ErrorNote error={createKey.error ?? revokeKey.error} />
              <pre className="overflow-x-auto rounded-md bg-background p-3 text-xs">{`curl -X POST ${location.origin}/api/ingest/logs \\
  -H "X-API-Key: <your key>" -H "Content-Type: application/json" \\
  -d '{"serviceName":"payment","level":"Error","message":"Database connection failed"}'`}</pre>
            </CardContent>
          </Card>
        )}

        {canEdit && (
          <Card>
            <CardHeader><CardTitle>Audit log</CardTitle></CardHeader>
            <CardContent className="max-h-72 space-y-1 overflow-y-auto text-sm">
              {audit.data?.map(a => <p key={a.id} className="flex flex-wrap gap-x-3"><span className="text-xs text-muted-foreground">{fmtTime(a.at)}</span><span>{a.action}</span><span className="text-muted-foreground">{a.details}</span><span className="text-xs text-muted-foreground">{a.actor}</span></p>)}
            </CardContent>
          </Card>
        )}

        {isOwner && (
          <Card className="border-red-500/30">
            <CardHeader><CardTitle className="text-red-400">Danger zone</CardTitle></CardHeader>
            <CardContent>
              <p className="mb-3 text-sm text-muted-foreground">Deleting a project removes its services, check history, incidents and logs permanently.</p>
              <ErrorNote error={deleteProject.error} />
              <Button variant="destructive" onClick={() => { if (confirm(`Permanently delete project "${project.name}"?`)) deleteProject.mutate() }}>Delete project</Button>
            </CardContent>
          </Card>
        )}
      </div>
    </>
  )
}
