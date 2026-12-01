import { useQuery } from '@tanstack/react-query'
import { baseUrl, getToken } from '../api/client'
import { keycloakReady } from '../features/auth/keycloak'

export function DevMePage() {
  const session = useQuery({
    queryKey: ['dev-me'],
    queryFn: async () => {
      await keycloakReady
      const token = await getToken()
      if (!token) return null

      const response = await fetch(`${baseUrl}/me`, {
        headers: { Authorization: `Bearer ${token}` },
      })
      if (!response.ok) throw new Error(`GET /me failed: ${response.status}`)

      return { token, user: await response.json() }
    },
    retry: false,
    gcTime: 0,
  })

  if (session.isPending) return <p>Loading...</p>
  if (session.isError) return <p>Could not load your session. Sign in and try again.</p>
  if (!session.data) return <p>Sign in through the app, then return to this page.</p>

  return (
    <>
      <p>Access token:</p>
      <textarea readOnly rows={8} cols={80} value={session.data.token} />
      <p>GET /me response:</p>
      <pre>{JSON.stringify(session.data.user, null, 2)}</pre>
    </>
  )
}
