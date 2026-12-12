import { useEffect, useState } from 'react'
import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr'
import { useQueryClient } from '@tanstack/react-query'
import { tokenStore } from './api'

export interface LiveEvent { kind: 'incident.opened' | 'incident.resolved' | 'notification'; title: string; severity?: string }

/** Subscribes to the SignalR hub for a project and refreshes cached queries when events arrive. */
export function useRealtime(projectId: string | null, onEvent?: (e: LiveEvent) => void) {
  const qc = useQueryClient()
  const [connected, setConnected] = useState(false)

  useEffect(() => {
    if (!projectId || !tokenStore.get()) return
    const connection = new HubConnectionBuilder()
      .withUrl('/hubs/live', { accessTokenFactory: () => tokenStore.get() ?? '' })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build()

    const refresh = (...keys: string[]) => keys.forEach(k => qc.invalidateQueries({ queryKey: [k, projectId] }))

    connection.on('check.completed', () => refresh('dashboard', 'services', 'graph', 'checks', 'metrics'))
    connection.on('incident.opened', (p: { title: string; severity: string }) => {
      refresh('dashboard', 'services', 'incidents', 'graph')
      qc.invalidateQueries({ queryKey: ['projects'] })
      onEvent?.({ kind: 'incident.opened', title: p.title, severity: p.severity })
    })
    connection.on('incident.resolved', (p: { title: string }) => {
      refresh('dashboard', 'services', 'incidents', 'graph')
      qc.invalidateQueries({ queryKey: ['projects'] })
      onEvent?.({ kind: 'incident.resolved', title: p.title })
    })
    connection.on('incident.updated', () => refresh('incidents', 'incident'))
    connection.on('notification', () => qc.invalidateQueries({ queryKey: ['notifications'] }))

    const subscribe = () => connection.invoke('Subscribe', projectId).then(() => setConnected(true)).catch(() => setConnected(false))
    connection.onreconnected(subscribe)
    connection.onclose(() => setConnected(false))
    connection.start().then(subscribe).catch(() => setConnected(false))

    return () => {
      setConnected(false)
      if (connection.state !== HubConnectionState.Disconnected) connection.stop()
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [projectId, qc])

  return connected
}
