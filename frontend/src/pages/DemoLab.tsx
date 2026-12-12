import { useState } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api } from '@/lib/api'
import { useAuth } from '@/lib/auth'
import { useProject } from '@/lib/project'
import type { Project } from '@/lib/types'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { ErrorNote, PageHeader } from '@/components/ui/misc'

const services = ['database', 'auth', 'payment', 'orders']
const modes = [
  { m: 'normal', l: 'Normal' },
  { m: 'slow', l: 'Slow (3s)' },
  { m: 'error', l: 'HTTP 500' },
  { m: 'down', l: 'HTTP 503' },
]
const DEMO = 'http://localhost:8090'

export default function DemoLab() {
  const { canWrite } = useAuth()
  const { select } = useProject()
  const qc = useQueryClient()
  const [message, setMessage] = useState('')

  const seed = useMutation({
    mutationFn: () => api<Project>('/demo/seed', { method: 'POST' }),
    onSuccess: async p => { await qc.invalidateQueries({ queryKey: ['projects'] }); select(p.id); setMessage(`Created “${p.name}” with 4 services. Checks start within a few seconds.`) },
  })
  const setMode = useMutation({
    mutationFn: async (v: { s: string; m: string }) => {
      const r = await fetch(`${DEMO}/${v.s}/mode/${v.m}`, { method: 'POST' })
      if (!r.ok) throw new Error(`Demo server answered ${r.status}`)
      return v
    },
    onSuccess: v => setMessage(`${v.s} is now in “${v.m}” mode.`),
  })

  return (
    <>
      <PageHeader title="Demo lab" description="Simulate real outages against the bundled demo microservices and watch IncidentIQ detect, correlate and resolve them." />
      <div className="space-y-4">
        <Card>
          <CardHeader><CardTitle>1. Create the demo project</CardTitle></CardHeader>
          <CardContent className="space-y-3 text-sm">
            <p className="text-muted-foreground">Registers database, auth, payment and orders with realistic dependencies (auth and payment depend on database; orders depends on auth and payment).</p>
            <Button disabled={!canWrite || seed.isPending} onClick={() => seed.mutate()}>Create demo project</Button>
            {!canWrite && <p className="text-xs text-muted-foreground">Viewer accounts cannot create projects.</p>}
            <ErrorNote error={seed.error} />
          </CardContent>
        </Card>
        <Card>
          <CardHeader><CardTitle>2. Break and fix services</CardTitle></CardHeader>
          <CardContent className="space-y-4">
            <p className="text-sm text-muted-foreground">Put <strong>database</strong> into HTTP 503 mode: auth, payment and orders fail as well (shared outage). After three failed checks, one root incident opens and the others are linked to it. Set it back to Normal to see automatic recovery.</p>
            {services.map(s => (
              <div key={s} className="flex flex-wrap items-center gap-2">
                <span className="w-24 text-sm font-medium">{s}</span>
                {modes.map(m => <Button key={m.m} size="sm" variant="outline" disabled={setMode.isPending} onClick={() => setMode.mutate({ s, m: m.m })}>{m.l}</Button>)}
              </div>
            ))}
            {message && <p className="text-sm text-emerald-400">{message}</p>}
            <ErrorNote error={setMode.error} />
            <p className="text-xs text-muted-foreground">These buttons call the demo server on {DEMO} (published by Docker Compose).</p>
          </CardContent>
        </Card>
      </div>
    </>
  )
}
