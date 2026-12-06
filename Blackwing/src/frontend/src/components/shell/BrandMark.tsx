import { Feather } from 'lucide-react'

import './BrandMark.css'

/** The Blackwing mark: a feather on a dark rounded tile. */
export function BrandMark({ size = 40 }: { size?: number }) {
  return (
    <span
      className="bw-brand-mark"
      style={{ width: size, height: size }}
      aria-hidden="true"
    >
      <Feather size={Math.round(size * 0.55)} />
    </span>
  )
}
