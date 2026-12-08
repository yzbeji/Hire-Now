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
    vi.fn(async () => Response.json([service])),
  )
})

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

it('fetches and displays followed sellers published services', async () => {
  renderPage()

  await screen.findByRole('heading', { level: 2, name: 'Garden cleanup' })
  screen.getByText('Home Repairs')
  screen.getByText('40–90')

  const sellerLink = screen.getByRole('link', { name: 'service provider' })
  expect(sellerLink.getAttribute('href')).toBe('/sellers/seller-17')

  const fetchMock = vi.mocked(fetch)
  expect(String(fetchMock.mock.calls[0][0])).toContain('/me/following/feed')
})
