type ApiError = Error & {
  status?: number
  payload?: { detail?: string; errors?: Record<string, string[]> }
}

/** The API's explanation for a failed call, or the fallback when it gave none. */
export function problemMessage(error: unknown, fallback: string) {
  const payload = (error as ApiError | null)?.payload
  const firstFieldError = Object.values(payload?.errors ?? {})[0]?.[0]
  return payload?.detail ?? firstFieldError ?? fallback
}

/** One message per form field, from an ASP.NET validation problem. */
export function fieldErrors(error: unknown): Record<string, string> {
  const payload = (error as ApiError | null)?.payload
  return Object.fromEntries(
    Object.entries(payload?.errors ?? {}).map(([key, messages]) => [
      key,
      messages[0],
    ]),
  )
}
