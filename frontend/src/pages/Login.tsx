import { useState, type FormEvent } from 'react'
import { Activity } from 'lucide-react'
import { useAuth } from '@/lib/auth'
import { Button } from '@/components/ui/button'
import { Input, Label, Select } from '@/components/ui/input'
import { Card, CardContent } from '@/components/ui/card'
import { ErrorNote } from '@/components/ui/misc'

export default function Login() {
  const { login, register } = useAuth()
  const [mode, setMode] = useState<'login' | 'register'>('login')
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [name, setName] = useState('')
  const [role, setRole] = useState<'Developer' | 'Viewer'>('Developer')
  const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true); setError(null)
    try {
      if (mode === 'login') await login(email, password)
      else await register(email, password, name, role)
    } catch (err) { setError(err) } finally { setBusy(false) }
  }

  return (
    <div className="flex min-h-full items-center justify-center p-4">
      <div className="w-full max-w-md">
        <div className="mb-6 flex items-center justify-center gap-2 text-2xl font-semibold">
          <Activity className="text-primary" /> Incident<span className="text-primary">IQ</span>
        </div>
        <p className="mb-6 text-center text-sm text-muted-foreground">Monitor services, correlate failures, investigate incidents faster.</p>
        <Card>
          <CardContent>
            <div className="mb-5 grid grid-cols-2 rounded-md bg-secondary p-1 text-sm">
              {(['login', 'register'] as const).map(m => (
                <button key={m} type="button" onClick={() => { setMode(m); setError(null) }}
                  className={`rounded px-3 py-1.5 cursor-pointer ${mode === m ? 'bg-background font-medium' : 'text-muted-foreground'}`}>
                  {m === 'login' ? 'Sign in' : 'Create account'}
                </button>
              ))}
            </div>
            <form className="space-y-4" onSubmit={submit}>
              {mode === 'register' && <div><Label htmlFor="name">Display name</Label><Input id="name" value={name} onChange={e => setName(e.target.value)} autoComplete="name" /></div>}
              <div><Label htmlFor="email">Email</Label><Input id="email" type="email" required value={email} onChange={e => setEmail(e.target.value)} autoComplete="email" /></div>
              <div>
                <Label htmlFor="password">Password</Label>
                <Input id="password" type="password" required minLength={mode === 'register' ? 10 : 1} value={password} onChange={e => setPassword(e.target.value)} autoComplete={mode === 'login' ? 'current-password' : 'new-password'} />
                {mode === 'register' && <p className="mt-1 text-xs text-muted-foreground">At least 10 characters with upper and lower case letters, a digit and a symbol.</p>}
              </div>
              {mode === 'register' && (
                <div>
                  <Label htmlFor="role">Account type</Label>
                  <Select id="role" value={role} onChange={e => setRole(e.target.value as 'Developer' | 'Viewer')}>
                    <option value="Developer">Developer – create and manage projects</option>
                    <option value="Viewer">Viewer – read-only access</option>
                  </Select>
                </div>
              )}
              <ErrorNote error={error} />
              <Button type="submit" className="w-full" disabled={busy}>{busy ? 'Please wait…' : mode === 'login' ? 'Sign in' : 'Create account'}</Button>
            </form>
          </CardContent>
        </Card>
      </div>
    </div>
  )
}
