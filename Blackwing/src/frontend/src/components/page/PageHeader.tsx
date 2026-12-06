import type { ReactNode } from 'react'

import './Page.css'

interface PageHeaderProps {
  eyebrow: ReactNode
  title: ReactNode
  description?: ReactNode
  /** Right-aligned slot for actions or badges. */
  aside?: ReactNode
}

export function PageHeader({ eyebrow, title, description, aside }: PageHeaderProps) {
  return (
    <div className="bw-page__header">
      <div className="bw-page__heading">
        <div className="armali-eyebrow">{eyebrow}</div>
        <h1>{title}</h1>
        {description != null && <p>{description}</p>}
      </div>
      {aside != null && <div className="bw-page__aside">{aside}</div>}
    </div>
  )
}
