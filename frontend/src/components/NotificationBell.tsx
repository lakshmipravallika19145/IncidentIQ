import { useState } from 'react'
import { Bell } from 'lucide-react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { api } from '@/lib/api'
import { fmtAgo } from '@/lib/format'
import type { AppNotification } from '@/lib/types'

export function NotificationBell() {
  const [open, setOpen] = useState(false)
  const qc = useQueryClient()
  const { data } = useQuery({
    queryKey: ['notifications'],
    queryFn: () => api<{ unread: number; items: AppNotification[] }>('/notifications'),
    refetchInterval: 60000,
  })
  const readAll = useMutation({
    mutationFn: () => api('/notifications/read-all', { method: 'POST' }),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['notifications'] }),
  })
  const readOne = useMutation({
    mutationFn: (id: string) => api(`/notifications/${id}/read`, { method: 'POST' }),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['notifications'] }),
  })

  return (
    <div className="relative">
      <button aria-label="Notifications" onClick={() => setOpen(o => !o)} className="relative rounded-md p-2 hover:bg-accent cursor-pointer">
        <Bell size={18} />
        {!!data?.unread && (
          <span className="absolute -right-0.5 -top-0.5 flex h-4 min-w-4 items-center justify-center rounded-full bg-red-500 px-1 text-[10px] font-bold text-white">
            {data.unread > 9 ? '9+' : data.unread}
          </span>
        )}
      </button>
      {open && (
        <>
          <div className="fixed inset-0 z-40" onClick={() => setOpen(false)} />
          <div className="absolute right-0 z-50 mt-2 w-80 rounded-lg border bg-card shadow-xl">
            <div className="flex items-center justify-between border-b px-4 py-3">
              <span className="text-sm font-semibold">Notifications</span>
              <button className="text-xs text-primary cursor-pointer" onClick={() => readAll.mutate()}>Mark all read</button>
            </div>
            <div className="max-h-96 overflow-y-auto">
              {data?.items.length === 0 && <p className="p-4 text-sm text-muted-foreground">You're all caught up.</p>}
              {data?.items.map(n => (
                <Link key={n.id} to={n.incidentId ? `/incidents/${n.incidentId}` : '/'}
                  onClick={() => { readOne.mutate(n.id); setOpen(false) }}
                  className={`block border-b px-4 py-3 text-sm hover:bg-accent ${n.isRead ? 'opacity-60' : ''}`}>
                  <p className="font-medium">{n.title}</p>
                  <p className="text-xs text-muted-foreground">{n.message}</p>
                  <p className="mt-1 text-[11px] text-muted-foreground">{fmtAgo(n.createdAt)}</p>
                </Link>
              ))}
            </div>
          </div>
        </>
      )}
    </div>
  )
}
