export type ServiceStatus = 'Unknown' | 'Healthy' | 'Degraded' | 'Down' | 'Paused'
export type Severity = 'Low' | 'Medium' | 'High' | 'Critical'
export type IncidentStatus = 'Open' | 'Acknowledged' | 'Investigating' | 'Resolved' | 'Closed'
export type ProjectRole = 'Viewer' | 'Developer' | 'Owner'

export interface User { id: string; email: string; displayName: string; roles: string[] }
export interface AuthResponse { token: string; expiresAt: string; user: User }
export interface Project { id: string; name: string; description?: string | null; retentionDays: number; createdAt: string; role: ProjectRole; serviceCount: number; openIncidents: number }
export interface Member { userId: string; email: string; displayName: string; role: ProjectRole; addedAt: string }
export interface ApiKey { id: string; name: string; prefix: string; createdAt: string; lastUsedAt?: string | null; revokedAt?: string | null }
export interface ApiKeyCreated { key: ApiKey; plainTextKey: string }

export interface Service {
  id: string; projectId: string; name: string; description?: string | null; url: string; method: string
  intervalSeconds: number; timeoutSeconds: number; expectedStatusCode: number; latencyThresholdMs: number
  failureThreshold: number; recoveryThreshold: number; isEnabled: boolean; status: ServiceStatus
  lastCheckAt?: string | null; lastStatusCode?: number | null; lastResponseTimeMs?: number | null; dependsOn: string[]
}
export interface ServiceInput {
  name: string; description?: string; url: string; method: string; intervalSeconds: number; timeoutSeconds: number
  expectedStatusCode: number; latencyThresholdMs: number; failureThreshold: number; recoveryThreshold: number
  isEnabled: boolean; dependsOn: string[]
}
export interface Check { id: number; serviceId: string; checkedAt: string; statusCode?: number | null; responseTimeMs: number; success: boolean; degraded: boolean; error?: string | null; trigger: string }

export interface Incident {
  id: string; projectId: string; serviceId: string; serviceName: string; title: string; severity: Severity; status: IncidentStatus
  assigneeId?: string | null; assigneeName?: string | null; rootCause?: string | null; startedAt: string
  acknowledgedAt?: string | null; resolvedAt?: string | null; parentIncidentId?: string | null; detectionReason?: string | null; childCount: number
}
export interface IncidentEvent { id: number; at: string; type: string; message: string; actor?: string | null }
export interface IncidentReport { id: string; kind: 'ai' | 'heuristic'; model?: string | null; content: string; createdAt: string }
export interface RelatedIncident { id: string; title: string; serviceName: string; severity: Severity; status: IncidentStatus }
export interface IncidentDetail { incident: Incident; events: IncidentEvent[]; parent?: RelatedIncident | null; children: RelatedIncident[]; reports: IncidentReport[] }

export interface LogEntry { id: number; serviceId?: string | null; serviceName?: string | null; timestamp: string; level: string; message: string; source?: string | null }
export interface Paged<T> { items: T[]; total: number; page: number; pageSize: number }
export interface LogPattern { pattern: string; count: number; level: string; example: string; lastSeen: string }
export interface LogAnalysis { levelCounts: Record<string, number>; topPatterns: LogPattern[]; byHour: { hour: string; errors: number; total: number }[]; hints: string[] }

export interface SeriesPoint { time: string; avgResponseMs: number; checks: number; failed: number; uptimePercent: number }
export interface ServiceMetrics { totalChecks: number; uptimePercent: number; errorRatePercent: number; avgResponseMs: number; p95ResponseMs: number; maxResponseMs: number; degradedChecks: number }
export interface ServiceMetricsResponse { metrics: ServiceMetrics; series: SeriesPoint[]; hours: number }
export interface Summary {
  services: number; healthy: number; degraded: number; down: number; paused: number; unknown: number; openIncidents: number
  uptime24h: number; errorRate24h: number; avgResponseMs24h: number; mttrMinutes30d?: number | null; checksLast24h: number
  series: SeriesPoint[]; perService: { serviceId: string; name: string; status: ServiceStatus; checks: number; uptimePercent: number; avgResponseMs: number }[]
}
export interface Graph { nodes: { id: string; name: string; status: ServiceStatus; url: string; hasOpenIncident: boolean }[]; edges: { source: string; target: string }[] }
export interface AppNotification { id: string; projectId: string; incidentId?: string | null; title: string; message: string; severity: string; createdAt: string; isRead: boolean }
export interface AdminUser { id: string; email: string; displayName: string; roles: string[]; createdAt: string; lockedOut: boolean }
export interface AuditEntry { id: number; at: string; action: string; details?: string | null; actor?: string | null }
