import { useEffect, useState, type FormEvent } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api } from '@/lib/api'
import type { Service, ServiceInput } from '@/lib/types'
import { Modal } from '@/components/ui/modal'
import { Button } from '@/components/ui/button'
import { Input, Label, Select, Textarea } from '@/components/ui/input'
import { ErrorNote } from '@/components/ui/misc'

const blank: ServiceInput = {
  name: '', description: '', url: 'https://', method: 'GET', intervalSeconds: 30, timeoutSeconds: 10, expectedStatusCode: 200,
  latencyThresholdMs: 1000, failureThreshold: 3, recoveryThreshold: 2, isEnabled: true, dependsOn: [],
}

export function ServiceFormModal({ open, onClose, projectId, service, services }: {
  open: boolean; onClose: () => void; projectId: string; service?: Service | null; services: Service[]
}) {
  const [form, setForm] = useState<ServiceInput>(blank)
  const qc = useQueryClient()

  useEffect(() => {
    if (!open) return
    setForm(service ? {
      name: service.name, description: service.description ?? '', url: service.url, method: service.method,
      intervalSeconds: service.intervalSeconds, timeoutSeconds: service.timeoutSeconds, expectedStatusCode: service.expectedStatusCode,
      latencyThresholdMs: service.latencyThresholdMs, failureThreshold: service.failureThreshold, recoveryThreshold: service.recoveryThreshold,
      isEnabled: service.isEnabled, dependsOn: service.dependsOn,
    } : blank)
  }, [open, service])

  const save = useMutation({
    mutationFn: () => service
      ? api<Service>(`/projects/${projectId}/services/${service.id}`, { method: 'PUT', body: form })
      : api<Service>(`/projects/${projectId}/services`, { method: 'POST', body: form }),
    onSuccess: () => {
      for (const k of ['services', 'dashboard', 'graph']) qc.invalidateQueries({ queryKey: [k, projectId] })
      onClose()
    },
  })

  const set = <K extends keyof ServiceInput>(k: K, v: ServiceInput[K]) => setForm(f => ({ ...f, [k]: v }))
  const num = (k: keyof ServiceInput) => (e: { target: { value: string } }) => set(k, Number(e.target.value) as never)
  const toggleDep = (id: string) => set('dependsOn', form.dependsOn.includes(id) ? form.dependsOn.filter(d => d !== id) : [...form.dependsOn, id])
  const submit = (e: FormEvent) => { e.preventDefault(); save.mutate() }
  const others = services.filter(s => s.id !== service?.id)

  return (
    <Modal open={open} onClose={onClose} title={service ? `Edit ${service.name}` : 'Register service'}>
      <form onSubmit={submit} className="space-y-4">
        <div className="grid gap-4 sm:grid-cols-2">
          <div><Label htmlFor="s-name">Name</Label><Input id="s-name" required minLength={2} value={form.name} onChange={e => set('name', e.target.value)} /></div>
          <div><Label htmlFor="s-method">HTTP method</Label>
            <Select id="s-method" value={form.method} onChange={e => set('method', e.target.value)}><option>GET</option><option>HEAD</option></Select></div>
        </div>
        <div><Label htmlFor="s-url">Health check URL</Label><Input id="s-url" type="url" required value={form.url} onChange={e => set('url', e.target.value)} placeholder="https://api.example.com/health" /></div>
        <div><Label htmlFor="s-desc">Description</Label><Textarea id="s-desc" className="min-h-14" value={form.description ?? ''} onChange={e => set('description', e.target.value)} /></div>
        <div className="grid gap-4 sm:grid-cols-3">
          <div><Label htmlFor="s-int">Interval (s)</Label><Input id="s-int" type="number" min={5} max={3600} required value={form.intervalSeconds} onChange={num('intervalSeconds')} /></div>
          <div><Label htmlFor="s-to">Timeout (s)</Label><Input id="s-to" type="number" min={1} max={120} required value={form.timeoutSeconds} onChange={num('timeoutSeconds')} /></div>
          <div><Label htmlFor="s-code">Expected status</Label><Input id="s-code" type="number" min={100} max={599} required value={form.expectedStatusCode} onChange={num('expectedStatusCode')} /></div>
          <div><Label htmlFor="s-lat">Latency threshold (ms)</Label><Input id="s-lat" type="number" min={10} required value={form.latencyThresholdMs} onChange={num('latencyThresholdMs')} /></div>
          <div><Label htmlFor="s-fail">Failures before alert</Label><Input id="s-fail" type="number" min={1} max={20} required value={form.failureThreshold} onChange={num('failureThreshold')} /></div>
          <div><Label htmlFor="s-rec">Healthy checks to recover</Label><Input id="s-rec" type="number" min={1} max={20} required value={form.recoveryThreshold} onChange={num('recoveryThreshold')} /></div>
        </div>
        {others.length > 0 && (
          <div>
            <Label>Depends on</Label>
            <div className="grid max-h-36 gap-1 overflow-y-auto rounded-md border p-2 sm:grid-cols-2">
              {others.map(s => (
                <label key={s.id} className="flex items-center gap-2 text-sm cursor-pointer">
                  <input type="checkbox" checked={form.dependsOn.includes(s.id)} onChange={() => toggleDep(s.id)} />{s.name}
                </label>
              ))}
            </div>
          </div>
        )}
        <label className="flex items-center gap-2 text-sm cursor-pointer"><input type="checkbox" checked={form.isEnabled} onChange={e => set('isEnabled', e.target.checked)} />Monitoring enabled</label>
        <ErrorNote error={save.error} />
        <div className="flex justify-end gap-2"><Button variant="ghost" onClick={onClose}>Cancel</Button><Button type="submit" disabled={save.isPending}>{service ? 'Save changes' : 'Register service'}</Button></div>
      </form>
    </Modal>
  )
}
