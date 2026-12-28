import { create } from 'zustand'
import { persist } from 'zustand/middleware'

interface AuthState {
  token: string | null
  expiresAt: number | null
  /** Swapped for new tokens before the old ones run out, so players stay signed in. */
  refreshToken: string | null
  /** Signed in as a guest from a session QR (can join, can't host). */
  guest: boolean
  signIn: (token: string, expiresInSeconds: number, refreshToken: string | null, guest?: boolean) => void
  signOut: () => void
}

export const useAuth = create<AuthState>()(
  persist(
    (set) => ({
      token: null,
      expiresAt: null,
      refreshToken: null,
      guest: false,
      signIn: (token, expiresIn, refreshToken, guest = false) =>
        set({ token, expiresAt: Date.now() + expiresIn * 1000, refreshToken, guest }),
      signOut: () => set({ token: null, expiresAt: null, refreshToken: null, guest: false }),
    }),
    { name: 'chibidink-auth' },
  ),
)

/** Renew this long before the token runs out, so a player is never caught with an expired one. */
const RENEW_BEFORE_MS = 24 * 60 * 60 * 1000

/** Current token, or null once it has expired. */
export function currentToken(): string | null {
  const { token, expiresAt } = useAuth.getState()
  return token && expiresAt && expiresAt > Date.now() ? token : null
}

let renewing: Promise<string | null> | null = null

/**
 * A token to send: the current one, renewed first when it runs out within a day. Signs out only when the server
 * refuses the refresh token (signed out everywhere, banned, or a year away); a network problem keeps the
 * sign-in and tries again on the next request.
 */
export async function freshToken(): Promise<string | null> {
  const { token, expiresAt, refreshToken } = useAuth.getState()
  if (token && expiresAt && expiresAt - Date.now() > RENEW_BEFORE_MS) return token
  if (!refreshToken) return currentToken()
  // One renewal at a time: requests that arrive meanwhile wait for it.
  renewing ??= renew(refreshToken).finally(() => (renewing = null))
  return renewing
}

async function renew(refreshToken: string): Promise<string | null> {
  let response: Response
  try {
    response = await fetch(`${import.meta.env.VITE_API_URL ?? ''}/api/auth/refresh`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
      body: JSON.stringify({ refreshToken }),
    })
  } catch {
    return currentToken() // offline: keep the sign-in, try again later
  }
  if (response.status === 401) {
    useAuth.getState().signOut()
    return null
  }
  if (!response.ok) return currentToken() // server trouble or too many requests: try again later
  const t = (await response.json()) as { accessToken: string; expiresIn: number; refreshToken: string }
  const { guest } = useAuth.getState()
  useAuth.getState().signIn(t.accessToken, t.expiresIn, t.refreshToken, guest)
  return t.accessToken
}
