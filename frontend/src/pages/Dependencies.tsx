import { useEffect, useMemo, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Background, Controls, Handle, MarkerType, Position, ReactFlow, type Edge, type Node, type NodeProps } from '@xyflow/react'
import { api } from '@/lib/api'
import { useProject } from '@/lib/project'
import type { Graph, Service, ServiceStatus } from '@/lib/types'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Label, Select } from '@/components/ui/input'
import { Empty, ErrorNote, PageHeader } from '@/components/ui/misc'

type ServiceNode = Node<{ name: string; status: ServiceStatus; incident: boolean }, 'service'>

const colors: Record<ServiceStatus, string> = { Healthy: '#34d399', Degraded: '#fbbf24', Down: '#f87171', Paused: '#71717a', Unknown: '#a1a1aa' }

function ServiceNodeView({ data }: NodeProps<ServiceNode>) {
  const c = colors[data.status]
  return (
    <div className="min-w-36 rounded-lg border-2 bg-card px-4 py-3 text-center shadow-lg" style={{ borderColor: c }}>
      <Handle type="target" position={Position.Bottom} style={{ background: c }} />
      <p className="text-sm font-semibold">{data.name}</p>
      <p className="mt-0.5 text-xs" style={{ color: c }}>{data.status}{data.incident ? ' · incident' : ''}</p>
      <Handle type="source" position={Position.Top} style={{ background: c }} />
    </div>
  )
}
const nodeTypes = { service: ServiceNodeView }

/** Layer = longest dependency chain beneath the service; dependencies sit at the top. */
function layout(graph: Graph): { nodes: ServiceNode[]; edges: Edge[] } {
  const deps = new Map<string, string[]>()
  graph.edges.forEach(e => deps.set(e.source, [...(deps.get(e.source) ?? []), e.target]))
  const memo = new Map<string, number>()
  const depth = (id: string, seen: Set<string> = new Set()): number => {
    if (memo.has(id)) return memo.get(id)!
    if (seen.has(id)) return 0
    seen.add(id)
    const d = Math.max(-1, ...(deps.get(id) ?? []).map(x => depth(x, seen))) + 1
    memo.set(id, d)
    return d
  }
  const layers = new Map<number, string[]>()
  graph.nodes.forEach(n => { const d = depth(n.id); layers.set(d, [...(layers.get(d) ?? []), n.id]) })

  const status = new Map(graph.nodes.map(n => [n.id, n.status]))
  const nodes: ServiceNode[] = graph.nodes.map(n => {
    const d = depth(n.id)
    const row = layers.get(d)!
    return {
      id: n.id, type: 'service', position: { x: (row.indexOf(n.id) - (row.length - 1) / 2) * 230, y: d * 140 },
      data: { name: n.name, status: n.status, incident: n.hasOpenIncident },
    }
  })
  const edges: Edge[] = graph.edges.map(e => {
    const bad = status.get(e.target) === 'Down' || status.get(e.target) === 'Degraded'
    return {
      id: `${e.source}-${e.target}`, source: e.source, target: e.target, animated: bad,
      style: { stroke: bad ? colors[status.get(e.target)!] : '#52525b', strokeWidth: 2 },
      markerEnd: { type: MarkerType.ArrowClosed, color: bad ? colors[status.get(e.target)!] : '#52525b' },
    }
  })
  return { nodes, edges }
}

export default function Dependencies() {
  const { projectId, canEdit } = useProject()
  const qc = useQueryClient()
  const [editId, setEditId] = useState('')
  const [selected, setSelected] = useState<string[]>([])

  const graph = useQuery({ queryKey: ['graph', projectId], queryFn: () => api<Graph>(`/projects/${projectId}/graph`), enabled: !!projectId, refetchInterval: 15000 })
  const services = useQuery({ queryKey: ['services', projectId], queryFn: () => api<Service[]>(`/projects/${projectId}/services`), enabled: !!projectId })
  const { nodes, edges } = useMemo(() => graph.data ? layout(graph.data) : { nodes: [], edges: [] }, [graph.data])

  useEffect(() => { setSelected(services.data?.find(s => s.id === editId)?.dependsOn ?? []) }, [editId, services.data])

  const save = useMutation({
    mutationFn: () => api(`/projects/${projectId}/services/${editId}/dependencies`, { method: 'PUT', body: { dependsOn: selected } }),
    onSuccess: () => { for (const k of ['graph', 'services']) qc.invalidateQueries({ queryKey: [k, projectId] }) },
  })

  if (!projectId) return <Empty title="Select or create a project first" />
  const others = (services.data ?? []).filter(s => s.id !== editId)

  return (
    <>
      <PageHeader title="Service dependencies" description="Arrows point from a service to what it depends on. A failing dependency turns its connections red and correlates downstream incidents." />
      <ErrorNote error={graph.error} />
      {nodes.length === 0 ? <Empty title="No services to visualise" hint="Register services first, then define their dependencies." /> : (
        <Card className="h-[28rem] overflow-hidden">
          <ReactFlow nodes={nodes} edges={edges} nodeTypes={nodeTypes} fitView fitViewOptions={{ padding: 0.3 }} nodesConnectable={false} colorMode="dark" proOptions={{ hideAttribution: true }}>
            <Background gap={24} color="#27272a" />
            <Controls showInteractive={false} />
          </ReactFlow>
        </Card>
      )}
      {canEdit && (services.data?.length ?? 0) > 1 && (
        <Card className="mt-4">
          <CardHeader><CardTitle>Edit dependencies</CardTitle></CardHeader>
          <CardContent className="space-y-4">
            <div className="max-w-sm"><Label htmlFor="dep-svc">Service</Label>
              <Select id="dep-svc" value={editId} onChange={e => setEditId(e.target.value)}><option value="">Choose a service…</option>{services.data?.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}</Select></div>
            {editId && (
              <>
                <div className="grid gap-2 sm:grid-cols-3">
                  {others.map(s => (
                    <label key={s.id} className="flex items-center gap-2 rounded-md border p-2 text-sm cursor-pointer">
                      <input type="checkbox" checked={selected.includes(s.id)} onChange={() => setSelected(x => x.includes(s.id) ? x.filter(i => i !== s.id) : [...x, s.id])} />depends on {s.name}
                    </label>
                  ))}
                </div>
                <ErrorNote error={save.error} />
                <Button disabled={save.isPending} onClick={() => save.mutate()}>Save dependencies</Button>
              </>
            )}
          </CardContent>
        </Card>
      )}
    </>
  )
}
