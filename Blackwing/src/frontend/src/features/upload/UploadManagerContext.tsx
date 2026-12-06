import {
  createContext,
  useContext,
  useEffect,
  useState,
  useSyncExternalStore,
  type PropsWithChildren,
} from 'react'

import { fetchImageStatuses, uploadImage } from './api'
import {
  UploadManager,
  type UploadSnapshot,
  type UploadTransport,
} from './uploadManager'

const UploadManagerContext = createContext<UploadManager | null>(null)

const defaultTransport: UploadTransport = {
  upload: uploadImage,
  fetchStatuses: (ids) => fetchImageStatuses(ids),
}

interface UploadManagerProviderProps extends PropsWithChildren {
  /** Replaces the network transport (tests). */
  transport?: UploadTransport
}

/**
 * Mounted around the signed-in shell, so uploads keep going while the user
 * moves around the app. Leaving or reloading the tab while files are still to be
 * sent asks for confirmation first.
 */
export function UploadManagerProvider({
  children,
  transport,
}: UploadManagerProviderProps) {
  const [manager] = useState(() => new UploadManager(transport ?? defaultTransport))
  const isSending = useSyncExternalStore(
    manager.subscribe,
    () => manager.getSnapshot().isSending,
  )

  useEffect(() => () => manager.dispose(), [manager])

  useEffect(() => {
    if (!isSending) return
    const warn = (event: BeforeUnloadEvent) => {
      event.preventDefault()
    }
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  }, [isSending])

  return (
    <UploadManagerContext.Provider value={manager}>
      {children}
    </UploadManagerContext.Provider>
  )
}

export function useUploadManager(): UploadManager {
  const manager = useContext(UploadManagerContext)
  if (manager === null) {
    throw new Error('useUploadManager must be used inside UploadManagerProvider.')
  }
  return manager
}

export function useUploads(): UploadSnapshot {
  const manager = useUploadManager()
  return useSyncExternalStore(manager.subscribe, manager.getSnapshot)
}
