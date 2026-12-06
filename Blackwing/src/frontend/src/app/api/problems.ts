import { isApiError } from './errors'

/** True when the server rejected `field` with a validation message. */
export function hasFieldProblem(error: unknown, field: string): boolean {
  return isApiError(error) && (error.problem?.errors?.[field]?.length ?? 0) > 0
}

/** The stable problem `code`, when the error is an API problem. */
export function problemCode(error: unknown): string | undefined {
  return isApiError(error) ? error.problem?.code : undefined
}
