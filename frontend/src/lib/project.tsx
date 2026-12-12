import { createContext, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { useQuery } from '@tanstack/react-query'
import { api } from './api'
import { useAuth } from './auth'
import type { Project } from './types'

interface ProjectState {
  projects: Project[]
  loading: boolean
  project: Project | null
  projectId: string | null
  select: (id: string) => void
  /** Developer+ on the project AND a global Developer/Admin. */
  canEdit: boolean
  isOwner: boolean
}

const KEY = 'incidentiq.project'
const Ctx = createContext<ProjectState | null>(null)

export function ProjectProvider({ children }: { children: ReactNode }) {
  const { canWrite } = useAuth()
  const [selected, setSelected] = useState<string | null>(localStorage.getItem(KEY))
  const { data: projects = [], isLoading } = useQuery({ queryKey: ['projects'], queryFn: () => api<Project[]>('/projects') })

  const project = useMemo(
    () => projects.find(p => p.id === selected) ?? projects[0] ?? null,
    [projects, selected],
  )

  useEffect(() => {
    if (project && project.id !== selected) setSelected(project.id)
  }, [project, selected])

  const value: ProjectState = {
    projects, loading: isLoading, project, projectId: project?.id ?? null,
    select: id => { localStorage.setItem(KEY, id); setSelected(id) },
    canEdit: canWrite && (project?.role === 'Developer' || project?.role === 'Owner'),
    isOwner: canWrite && project?.role === 'Owner',
  }
  return <Ctx.Provider value={value}>{children}</Ctx.Provider>
}

export function useProject() {
  const v = useContext(Ctx)
  if (!v) throw new Error('useProject must be used inside ProjectProvider')
  return v
}
