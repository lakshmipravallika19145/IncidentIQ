import { useCallback, useState } from 'react'
import { Link, NavLink, Outlet } from 'react-router-dom'
import { Activity, AlertTriangle, FlaskConical, GitBranch, LayoutDashboard, LogOut, ScrollText, Server, Settings, Shield, Plus, X } from 'lucide-react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useAuth } from '@/lib/auth'
import { useProject } from '@/lib/project'
import { useRealtime, type LiveEvent } from '@/lib/realtime'
import { api } from '@/lib/api'
import { cn } from '@/lib/utils'
import { Button } from '@/components/ui/button'
import { Select } from '@/components/ui/input'
import { Modal } from '@/components/ui/modal'
import { Input, Label } from '@/components/ui/input'
import { ErrorNote } from '@/components/ui/misc'
import { NotificationBell } from './NotificationBell'
import type { Project } from '@/lib/types'

const nav = [
  { to: '/', label: 'Dashboard', icon: LayoutDashboard, end: true },
  { to: '/services', label: 'Services', icon: Server },
  { to: '/incidents', label: 'Incidents', icon: AlertTriangle },
  { to: '/logs', label: 'Logs', icon: ScrollText },
  { to: '/dependencies', label: 'Dependencies', icon: GitBranch },
  { to: '/settings', label: 'Project settings', icon: Settings },
  { to: '/demo', label: 'Demo lab', icon: FlaskConical },
]

interface Toast { id: number; event: LiveEvent }

export function Layout() {
  const { user, logout, isAdmin, canWrite } = useAuth()
  const { projects, project, projectId, select } = useProject()
  const qc = useQueryClient()
  const [toasts, setToasts] = useState<Toast[]>([])
  const [creating, setCreating] = useState(false)
  const [name, setName] = useState('')

  const onEvent = useCallback((event: LiveEvent) => {
    const id = Date.now() + Math.random()
    setToasts(t => [...t.slice(-3), { id, event }])
    setTimeout(() => setToasts(t => t.filter(x => x.id !== id)), 8000)
  }, [])
  const live = useRealtime(projectId, onEvent)

  const create = useMutation({
    mutationFn: () => api<Project>('/projects', { method: 'POST', body: { name, retentionDays: 30 } }),
    onSuccess: async p => { await qc.invalidateQueries({ queryKey: ['projects'] }); select(p.id); setCreating(false); setName('') },
  })

  return (
    <div className="flex min-h-full">
      <aside className="sticky top-0 hidden h-screen w-60 shrink-0 flex-col border-r bg-card/50 p-4 md:flex">
        <Link to="/" className="mb-6 flex items-center gap-2 px-2 text-lg font-semibold">
          <Activity className="text-primary" size={20} /> Incident<span className="text-primary">IQ</span>
        </Link>
        <nav className="flex flex-1 flex-col gap-1">
          {nav.map(n => (
            <NavLink key={n.to} to={n.to} end={n.end}
              className={({ isActive }) => cn('flex items-center gap-3 rounded-md px-3 py-2 text-sm text-muted-foreground hover:bg-accent hover:text-foreground', isActive && 'bg-accent text-foreground')}>
              <n.icon size={16} />{n.label}
            </NavLink>
          ))}
          {isAdmin && (
            <NavLink to="/admin" className={({ isActive }) => cn('flex items-center gap-3 rounded-md px-3 py-2 text-sm text-muted-foreground hover:bg-accent hover:text-foreground', isActive && 'bg-accent text-foreground')}>
              <Shield size={16} />Admin
            </NavLink>
          )}
        </nav>
        <div className="border-t pt-4">
          <p className="truncate px-2 text-sm font-medium">{user?.displayName || user?.email}</p>
          <p className="truncate px-2 text-xs text-muted-foreground">{user?.roles.join(', ')}</p>
          <Button variant="ghost" size="sm" className="mt-2 w-full justify-start" onClick={logout}><LogOut size={14} />Sign out</Button>
        </div>
      </aside>

      <div className="flex min-w-0 flex-1 flex-col">
        <header className="sticky top-0 z-30 flex items-center gap-3 border-b bg-background/80 px-4 py-3 backdrop-blur md:px-8">
          <Select className="max-w-64" value={projectId ?? ''} onChange={e => select(e.target.value)} aria-label="Project">
            {projects.length === 0 && <option value="">No projects</option>}
            {projects.map(p => <option key={p.id} value={p.id}>{p.name}</option>)}
          </Select>
          {canWrite && <Button variant="outline" size="sm" onClick={() => setCreating(true)}><Plus size={14} />Project</Button>}
          {project && project.openIncidents > 0 && (
            <Link to="/incidents" className="rounded-full border border-red-500/30 bg-red-500/10 px-3 py-1 text-xs font-medium text-red-400">
              {project.openIncidents} open incident{project.openIncidents > 1 ? 's' : ''}
            </Link>
          )}
          <div className="ml-auto flex items-center gap-3">
            <span className={cn('flex items-center gap-1.5 text-xs', live ? 'text-emerald-400' : 'text-muted-foreground')}>
              <span className={cn('h-2 w-2 rounded-full', live ? 'bg-emerald-400' : 'bg-zinc-500')} />{live ? 'Live' : 'Offline'}
            </span>
            <NotificationBell />
          </div>
        </header>

        <nav className="flex gap-1 overflow-x-auto border-b px-3 py-2 md:hidden">
          {[...nav, ...(isAdmin ? [{ to: '/admin', label: 'Admin', icon: Shield, end: false }] : [])].map(n => (
            <NavLink key={n.to} to={n.to} end={n.end} className={({ isActive }) => cn('whitespace-nowrap rounded-md px-3 py-1.5 text-xs text-muted-foreground', isActive && 'bg-accent text-foreground')}>{n.label}</NavLink>
          ))}
        </nav>

        <main className="mx-auto w-full max-w-7xl flex-1 p-4 md:p-8"><Outlet /></main>
      </div>

      <div className="fixed bottom-4 right-4 z-50 flex w-80 flex-col gap-2">
        {toasts.map(t => (
          <div key={t.id} className={cn('flex items-start gap-3 rounded-lg border bg-card p-3 shadow-xl', t.event.kind === 'incident.opened' ? 'border-red-500/40' : 'border-emerald-500/40')}>
            <div className="flex-1 text-sm">
              <p className="font-medium">{t.event.kind === 'incident.opened' ? 'Incident opened' : 'Incident resolved'}</p>
              <p className="text-xs text-muted-foreground">{t.event.title}</p>
            </div>
            <button aria-label="Dismiss" className="text-muted-foreground cursor-pointer" onClick={() => setToasts(x => x.filter(y => y.id !== t.id))}><X size={14} /></button>
          </div>
        ))}
      </div>

      <Modal open={creating} onClose={() => setCreating(false)} title="New project" className="max-w-md">
        <form className="space-y-4" onSubmit={e => { e.preventDefault(); create.mutate() }}>
          <div><Label htmlFor="pname">Project name</Label><Input id="pname" autoFocus required minLength={2} value={name} onChange={e => setName(e.target.value)} /></div>
          <ErrorNote error={create.error} />
          <Button type="submit" disabled={create.isPending}>Create project</Button>
        </form>
      </Modal>
    </div>
  )
}
