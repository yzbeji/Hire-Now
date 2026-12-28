import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { FeedServicesPage } from './FeedServicesPage'

vi.mock('../features/auth/keycloak', () => ({
  keycloak: {
    authenticated: false,
    updateToken: vi.fn().mockResolvedValue(false),
  },
}))

const service = {
  id: 17,
  sellerUserId: 'seller-17',
  title: 'Garden cleanup',
  description: 'Seasonal garden maintenance.',
  category: 'Home Repairs',
  minimumPrice: 40,
  maximumPrice: 90,
}

function renderPage() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  })

  render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter>
        <FeedServicesPage />
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

beforeEach(() => {
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input)
      if (url.includes('/me/following/feed')) return Response.json([service])
      if (url.includes('/me/following')) return Response.json([{ userId: 'seller-17' }])
      return Response.json({ userId: 'seller-17', displayName: 'Gina Gardens', profilePhoto: '' })
    }),
  )
})

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

it('fetches and displays followed sellers published services', async () => {
  renderPage()

  await screen.findByRole('heading', { level: 2, name: 'Garden cleanup' })
  // The card shows the category on its cover and under the title.
  expect(screen.getAllByText('Home Repairs').length).toBeGreaterThan(0)

  const sellerLink = await screen.findByRole('link', { name: /Gina Gardens/ })
  expect(sellerLink.getAttribute('href')).toBe('/sellers/seller-17')

  const fetchMock = vi.mocked(fetch)
  expect(fetchMock.mock.calls.some(([url]) => String(url).includes('/me/following/feed'))).toBe(true)
})
