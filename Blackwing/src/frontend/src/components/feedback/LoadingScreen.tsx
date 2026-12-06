import { Spinner } from '@/components/ui'

import './SystemScreens.css'

export function LoadingScreen() {
  return (
    <main className="bw-system-screen" aria-busy="true">
      <Spinner size="lg" label="Loading Blackwing" />
    </main>
  )
}
