import '@testing-library/jest-dom/vitest'

import { cleanup } from '@testing-library/react'
import { afterEach } from 'vitest'

// Unmount React trees between tests so component tests stay isolated. Shared
// test helpers live under src/test and are never imported by production code.
afterEach(() => {
  cleanup()
})
