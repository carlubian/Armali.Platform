import { useEffect, useReducer } from 'react'

import type { Tag } from '@/features/tags/api'

/**
 * Tagging-session state kept in the browser tab (`sessionStorage`): it survives
 * a reload but not closing the tab, and never reaches the server
 * (ARCHITECTURE 3).
 */
export interface QueueSession {
  /** Images validated or rejected in this session. */
  done: number
  /** Validations so far; stamps recently used tags. */
  validations: number
  pinned: Tag[]
  /** The last tag added to any image: the one Alt+P pins. */
  lastAdded: Tag | null
  /** Tags of validated images, with the validation number that last used them. */
  recent: { tag: Tag; usedAt: number }[]
  /** Tags of the last image validated in this session (Copy from previous). */
  previous: Tag[] | null
  /** Tags chosen on images not decided yet (skipped ones keep theirs). */
  drafts: Record<string, Tag[]>
}

export type QueueSessionAction =
  | { type: 'draft'; imageId: string; tags: Tag[] }
  | { type: 'tagAdded'; tag: Tag }
  | { type: 'validated'; imageId: string; tags: Tag[] }
  | { type: 'rejected'; imageId: string }
  | { type: 'restored' }
  | { type: 'togglePin' }
  | { type: 'unpin'; tagId: string }
  | { type: 'forgetTag'; tagId: string }
  /** Not-yet-created tags (`newTag`) now created: real tags by temporary id. */
  | { type: 'tagsCreated'; created: Record<string, Tag> }

export const queueSessionStorageKey = 'blackwing.queue.session'
const maxRecent = 60

export const emptySession: QueueSession = {
  done: 0,
  validations: 0,
  pinned: [],
  lastAdded: null,
  recent: [],
  previous: null,
  drafts: {},
}

function withoutDraft(drafts: Record<string, Tag[]>, imageId: string) {
  const next = { ...drafts }
  delete next[imageId]
  return next
}

export function queueSessionReducer(
  state: QueueSession,
  action: QueueSessionAction,
): QueueSession {
  switch (action.type) {
    case 'draft':
      return { ...state, drafts: { ...state.drafts, [action.imageId]: action.tags } }
    case 'tagAdded':
      return { ...state, lastAdded: action.tag }
    case 'validated': {
      const used = new Set(action.tags.map((tag) => tag.id))
      return {
        ...state,
        done: state.done + 1,
        validations: state.validations + 1,
        previous: action.tags,
        drafts: withoutDraft(state.drafts, action.imageId),
        recent: [
          ...action.tags.map((tag) => ({ tag, usedAt: state.validations })),
          ...state.recent.filter((entry) => !used.has(entry.tag.id)),
        ].slice(0, maxRecent),
      }
    }
    case 'rejected':
      return { ...state, done: state.done + 1 }
    case 'restored':
      return { ...state, done: Math.max(0, state.done - 1) }
    case 'togglePin': {
      const tag = state.lastAdded
      if (tag === null) return state
      const pinned = state.pinned.some((entry) => entry.id === tag.id)
      return {
        ...state,
        pinned: pinned
          ? state.pinned.filter((entry) => entry.id !== tag.id)
          : [...state.pinned, tag],
      }
    }
    case 'unpin':
      return {
        ...state,
        pinned: state.pinned.filter((tag) => tag.id !== action.tagId),
      }
    case 'forgetTag': {
      // A tag the server no longer knows (deleted elsewhere).
      const keep = (tag: Tag) => tag.id !== action.tagId
      return {
        ...state,
        pinned: state.pinned.filter(keep),
        lastAdded: state.lastAdded?.id === action.tagId ? null : state.lastAdded,
        recent: state.recent.filter((entry) => keep(entry.tag)),
        previous: state.previous?.filter(keep) ?? null,
        drafts: Object.fromEntries(
          Object.entries(state.drafts).map(([id, tags]) => [id, tags.filter(keep)]),
        ),
      }
    }
    case 'tagsCreated': {
      const real = (tag: Tag) => action.created[tag.id] ?? tag
      const all = (tags: readonly Tag[]) => uniqueTags(tags.map(real))
      return {
        ...state,
        pinned: all(state.pinned),
        lastAdded: state.lastAdded === null ? null : real(state.lastAdded),
        recent: state.recent.map((entry) => ({ ...entry, tag: real(entry.tag) })),
        previous: state.previous === null ? null : all(state.previous),
        drafts: Object.fromEntries(
          Object.entries(state.drafts).map(([id, tags]) => [id, all(tags)]),
        ),
      }
    }
  }
}

export function loadQueueSession(): QueueSession {
  try {
    const raw = window.sessionStorage.getItem(queueSessionStorageKey)
    if (raw === null) return emptySession
    return { ...emptySession, ...(JSON.parse(raw) as Partial<QueueSession>) }
  } catch {
    return emptySession
  }
}

export function useQueueSession() {
  const [session, dispatch] = useReducer(
    queueSessionReducer,
    undefined,
    loadQueueSession,
  )
  useEffect(() => {
    try {
      window.sessionStorage.setItem(queueSessionStorageKey, JSON.stringify(session))
    } catch {
      // Storage full or disabled: the session simply does not survive a reload.
    }
  }, [session])
  return [session, dispatch] as const
}

/** Unique by id, keeping the first occurrence's order. */
export function uniqueTags(tags: readonly Tag[]): Tag[] {
  const seen = new Set<string>()
  return tags.filter((tag) => (seen.has(tag.id) ? false : (seen.add(tag.id), true)))
}
