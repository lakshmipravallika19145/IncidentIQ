import { cva, type VariantProps } from 'class-variance-authority'
import type { HTMLAttributes } from 'react'
import { cn } from '@/lib/utils'

const badgeVariants = cva('inline-flex items-center gap-1.5 rounded-full border px-2.5 py-0.5 text-xs font-medium', {
  variants: {
    variant: {
      default: 'border-border bg-secondary text-secondary-foreground',
      success: 'border-emerald-500/30 bg-emerald-500/10 text-emerald-400',
      warning: 'border-amber-500/30 bg-amber-500/10 text-amber-400',
      danger: 'border-red-500/30 bg-red-500/10 text-red-400',
      info: 'border-sky-500/30 bg-sky-500/10 text-sky-400',
      muted: 'border-border bg-transparent text-muted-foreground',
    },
  },
  defaultVariants: { variant: 'default' },
})

export function Badge({ className, variant, ...props }: HTMLAttributes<HTMLSpanElement> & VariantProps<typeof badgeVariants>) {
  return <span className={cn(badgeVariants({ variant }), className)} {...props} />
}
