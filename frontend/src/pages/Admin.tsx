import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '@/lib/api'
import { useAuth } from '@/lib/auth'
import { fmtTime } from '@/lib/format'
import type { AdminUser } from '@/lib/types'
import { Badge } from '@/components/ui/badge'
import { Card } from '@/components/ui/card'
import { Select } from '@/components/ui/input'
import { ErrorNote, PageHeader, PageLoading } from '@/components/ui/misc'

export default function Admin() {
  const { user } = useAuth()
  const qc = useQueryClient()
  const { data, isLoading, error } = useQuery({ queryKey: ['admin-users'], queryFn: () => api<AdminUser[]>('/admin/users') })
  const setRole = useMutation({
    mutationFn: (v: { id: string; role: string }) => api(`/admin/users/${v.id}/role`, { method: 'PUT', body: { role: v.role } }),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['admin-users'] }),
  })
  if (isLoading) return <PageLoading />
  return (
    <>
      <PageHeader title="User administration" description="Global roles: Admin (everything), Developer (manage projects), Viewer (read-only)." />
      <div className="mb-4 space-y-2"><ErrorNote error={error ?? setRole.error} /></div>
      <Card className="overflow-hidden">
        <table className="w-full text-sm">
          <thead className="text-left text-xs text-muted-foreground"><tr><th className="px-4 py-3">User</th><th>Role</th><th>Joined</th><th /></tr></thead>
          <tbody>
            {data?.map(u => (
              <tr key={u.id} className="border-t">
                <td className="px-4 py-3"><p className="font-medium">{u.displayName}</p><p className="text-xs text-muted-foreground">{u.email}</p></td>
                <td>
                  <Select className="w-36" value={u.roles[0] ?? 'Viewer'} disabled={u.id === user?.id} onChange={e => setRole.mutate({ id: u.id, role: e.target.value })}>
                    <option>Admin</option><option>Developer</option><option>Viewer</option>
                  </Select>
                </td>
                <td className="text-xs text-muted-foreground">{fmtTime(u.createdAt)}</td>
                <td>{u.lockedOut && <Badge variant="danger">Locked</Badge>}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </Card>
    </>
  )
}
