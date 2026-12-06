import { render } from '@testing-library/react'

import { App, appQueryClient } from '@/app/App'
import { resetCsrfToken } from '@/app/api/client'

/** Renders the whole application at `path` with a clean query cache. */
export function renderApp(path = '/') {
  appQueryClient.clear()
  resetCsrfToken()
  window.history.replaceState({}, '', path)
  return render(<App />)
}
