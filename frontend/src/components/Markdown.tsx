import type { ReactNode } from 'react'

/** Tiny, XSS-safe Markdown renderer (headings, lists, code, bold) for reports. Never uses dangerouslySetInnerHTML. */
function inline(text: string): ReactNode[] {
  return text.split(/(\*\*[^*]+\*\*|`[^`]+`)/g).map((part, i) => {
    if (part.startsWith('**') && part.endsWith('**')) return <strong key={i}>{part.slice(2, -2)}</strong>
    if (part.startsWith('`') && part.endsWith('`')) return <code key={i} className="rounded bg-secondary px-1 py-0.5 text-xs">{part.slice(1, -1)}</code>
    return part
  })
}

export function Markdown({ source }: { source: string }) {
  const lines = source.split('\n')
  const out: ReactNode[] = []
  let list: ReactNode[] = []
  const flush = (key: number) => {
    if (list.length) { out.push(<ul key={`ul${key}`} className="my-2 list-disc space-y-1 pl-5">{list}</ul>); list = [] }
  }
  lines.forEach((raw, i) => {
    const line = raw.trimEnd()
    const bullet = /^\s*(?:[-*]|\d+\.)\s+(.*)$/.exec(line)
    if (bullet) { list.push(<li key={i}>{inline(bullet[1])}</li>); return }
    flush(i)
    if (/^#{1,2}\s/.test(line)) out.push(<h3 key={i} className="mt-4 text-sm font-semibold">{inline(line.replace(/^#+\s/, ''))}</h3>)
    else if (/^#{3,}\s/.test(line)) out.push(<h4 key={i} className="mt-3 text-sm font-medium">{inline(line.replace(/^#+\s/, ''))}</h4>)
    else if (line.startsWith('>')) out.push(<p key={i} className="my-2 border-l-2 pl-3 text-xs text-muted-foreground">{inline(line.replace(/^>\s?/, ''))}</p>)
    else if (line.trim()) out.push(<p key={i} className="my-1">{inline(line)}</p>)
  })
  flush(lines.length)
  return <div className="text-sm leading-relaxed">{out}</div>
}
