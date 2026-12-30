import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import type { ReactNode } from 'react'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { routes } from '../../routes'
import type { OrderDetail } from './useOrder'

// HN-20, HN-21 and HN-22 against a fake API, without a real-time connection.
vi.mock('../chat/RealtimeProvider', () => ({
  RealtimeProvider: ({ children }: { children: ReactNode }) => children,
}))

vi.mock('../auth/keycloak', () => ({
  keycloak: {
    authenticated: true,
    token: 'test-token',
    updateToken: vi.fn().mockResolvedValue(false),
    login: vi.fn(),
    register: vi.fn(),
  },
  keycloakReady: Promise.resolve(),
}))

type Me = { id: string; roles: string[] }

let me: Me
let payoutStatus: string
let order: OrderDetail
let calls: { method: string; path: string; body?: unknown }[]
let deliverResponse: () => Response
const assign = vi.fn()

const seller: Me = { id: 'seller-1', roles: ['Seller'] }
const buyer: Me = { id: 'buyer-1', roles: ['Buyer'] }

function orderWith(
  status: OrderDetail['order']['status'],
  extra: Partial<OrderDetail> = {},
): OrderDetail {
  return {
    order: {
      id: 7,
      serviceId: 1,
      serviceTitle: 'Logo design',
      buyerId: buyer.id,
      sellerId: seller.id,
      buyerName: 'Bea',
      sellerName: 'Sam',
      status,
      finalPrice: 150,
      createdAt: '2026-12-01T10:00:00Z',
    },
    requirements: 'A logo for my bakery.',
    desiredDeadline: null,
    declineReason: null,
    nextAction: status === 'Completed' ? 'LeaveReview' : null,
    canWithdraw: status === 'Requested' || status === 'Accepted',
    viewerRole: me.id === buyer.id ? 'Buyer' : 'Seller',
    timeline: [],
    deliveryDate: '2099-12-20',
    payment: null,
    delivery: null,
    ...extra,
  }
}

function stubApi() {
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string, init: RequestInit = {}) => {
      const path = new URL(url).pathname
      const method = init.method ?? 'GET'
      calls.push({ method, path, body: init.body })

      if (path === '/me') return Response.json({ ...me, username: me.id })
      if (path === '/conversations') return Response.json([])
      if (path === '/notifications/unread-count')
        return Response.json({ count: 0 })
      if (path === '/me/payouts') return Response.json({ status: payoutStatus })
      if (path === '/me/payouts/onboarding-link')
        return Response.json({ url: 'https://connect.stripe.test/onboard' })
      if (path === '/seller/requests')
        return Response.json([
          {
            id: 7,
            serviceId: 1,
            serviceTitle: 'Logo design',
            buyerId: buyer.id,
            buyerName: 'Bea',
            minimumPrice: 100,
            maximumPrice: 200,
            message: 'A logo for my bakery.',
            budget: 120,
            preferredDate: null,
            status: 'Requested',
            createdAt: '2026-12-01T10:00:00Z',
            finalPrice: null,
            deliveryDate: null,
            declineReason: null,
          },
        ])
      if (path === '/me/orders/7/review' && method === 'POST') {
        order.review = { stars: 5, comment: 'Great work', canCreate: false, canEdit: true }
        return new Response(null, { status: 204 })
      }
      if (path === '/me/orders/7') return Response.json(order)
      if (path === '/me/orders') return Response.json([order.order])
      if (path === '/seller/requests/count') return Response.json({ count: 1 })
      if (path === '/me/orders/7/withdraw') {
        order = orderWith('Cancelled', { canWithdraw: false })
        return Response.json(order)
      }
      if (path === '/me/orders/7/checkout')
        return Response.json({ url: 'https://checkout.stripe.test/cs_1' })
      if (path === '/seller/orders/7/deliver') return deliverResponse()
      if (path === '/me/orders/7/approve')
        return new Response(null, { status: 204 })
      return new Response(null, { status: 404 })
    }),
  )
}

function renderAt(path: string) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  })
  render(
    <QueryClientProvider client={queryClient}>
      <RouterProvider
        router={createMemoryRouter(routes, { initialEntries: [path] })}
      />
    </QueryClientProvider>,
  )
  return queryClient
}

beforeEach(() => {
  me = seller
  payoutStatus = 'Active'
  order = orderWith('Accepted')
  calls = []
  deliverResponse = () => new Response(null, { status: 204 })
  stubApi()
  vi.stubGlobal('location', { ...window.location, assign })
})

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
  assign.mockReset()
})

it('blocks accepting requests until payouts are active', async () => {
  payoutStatus = 'Pending'
  renderAt('/seller')

  expect(await screen.findByText(/Connect your payout account/)).toBeTruthy()
  expect(
    (screen.getByRole('button', { name: 'Accept' }) as HTMLButtonElement)
      .disabled,
  ).toBe(true)
  expect(
    screen.getByRole('link', { name: 'Set up payouts' }).getAttribute('href'),
  ).toBe('/seller/payouts')
})

it('also gates acceptance on the filtered requests page', async () => {
  payoutStatus = 'Pending'
  renderAt('/seller/requests')

  expect(await screen.findByText(/Connect your payout account/)).toBeTruthy()
  expect((screen.getByRole('button', { name: 'Accept' }) as HTMLButtonElement).disabled).toBe(true)
  expect(screen.getByLabelText('Status')).toBeTruthy()
})

it('keeps the timeline and withdrawal alongside payment controls', async () => {
  me = buyer
  order = orderWith('Accepted', {
    nextAction: 'PayNow',
    timeline: [{ status: 'Accepted', changedAt: '2026-12-01T10:00:00Z', changedBy: seller.id, changedByName: 'Sam' }],
  })
  renderAt('/orders/7')

  expect(await screen.findByRole('heading', { name: 'Timeline' })).toBeTruthy()
  expect(screen.getByRole('button', { name: /Pay now/ })).toBeTruthy()
  fireEvent.click(screen.getByRole('button', { name: 'Withdraw request' }))
  await vi.waitFor(() => expect(calls.some((c) => c.method === 'POST' && c.path === '/me/orders/7/withdraw')).toBe(true))
  await vi.waitFor(() => expect(screen.queryByRole('button', { name: 'Withdraw request' })).toBeNull())
})

it('refreshes order details using the realtime user cache prefix', async () => {
  me = buyer
  order = orderWith('Accepted')
  const queryClient = renderAt('/orders/7')
  await screen.findByRole('button', { name: /Pay now/ })

  order = orderWith('Paid', { payment: 'Held' })
  await queryClient.invalidateQueries({ queryKey: ['orders', buyer.id] })

  expect(await screen.findByText(/Payment held by HireNow/)).toBeTruthy()
  expect(screen.queryByRole('button', { name: /Pay now/ })).toBeNull()
})

it('posts a service review and allows editing it', async () => {
  me = buyer
  order = orderWith('Completed', {
    payment: 'Released',
    review: { stars: null, comment: null, canCreate: true, canEdit: false },
  })
  renderAt('/orders/7')
  const post = await screen.findByRole('button', { name: 'Post review' })
  expect((post as HTMLButtonElement).disabled).toBe(true)
  fireEvent.click(screen.getByRole('radio', { name: '5 Stars' }))
  fireEvent.change(screen.getByLabelText('Comment'), { target: { value: 'Great work' } })
  fireEvent.click(post)
  expect(await screen.findByRole('button', { name: 'Save changes' })).toBeTruthy()
  expect(calls).toContainEqual({
    method: 'POST',
    path: '/me/orders/7/review',
    body: JSON.stringify({ stars: 5, comment: 'Great work' }),
  })
})

it('allows cancelling a paid order before the deadline', async () => {
  me = buyer
  order = orderWith('Paid', { payment: 'Held', canCancel: true, cancelDeadline: '2099-12-20T00:00:00Z' })
  renderAt('/orders/7')
  fireEvent.click(await screen.findByRole('button', { name: 'Cancel order' }))
  expect(await screen.findByRole('button', { name: 'Cancel order and refund' })).toBeTruthy()
})

it('refreshes history with the same realtime prefix as order details', async () => {
  me = buyer
  const queryClient = renderAt('/orders')
  await screen.findByRole('link', { name: 'Logo design' })

  order = orderWith('Completed')
  order.order.serviceTitle = 'Updated logo design'
  await queryClient.invalidateQueries({ queryKey: ['orders', buyer.id] })

  expect(await screen.findByRole('link', { name: 'Updated logo design' })).toBeTruthy()
})

it('polls after Stripe returns until the webhook marks the order paid', async () => {
  me = buyer
  order = orderWith('Accepted')
  renderAt('/orders/7?payment=success')
  await screen.findByText(/confirming your payment with Stripe/)
  expect(screen.queryByRole('button', { name: /Pay now/ })).toBeNull()
  expect(screen.queryByRole('button', { name: 'Withdraw request' })).toBeNull()
  expect(screen.queryByText(/Pay to confirm the order/)).toBeNull()

  order = orderWith('Paid', { payment: 'Held' })

  await vi.waitFor(() => expect(screen.getByText(/Payment held by HireNow/)).toBeTruthy(), { timeout: 5000 })
  expect(screen.queryByText(/confirming your payment with Stripe/)).toBeNull()
})

it('starts Stripe onboarding from the payouts page', async () => {
  payoutStatus = 'NotConnected'
  renderAt('/seller/payouts')

  expect(await screen.findByText('Not connected')).toBeTruthy()
  fireEvent.click(screen.getByRole('button', { name: 'Set up payouts' }))

  await vi.waitFor(() =>
    expect(assign).toHaveBeenCalledWith('https://connect.stripe.test/onboard'),
  )
})

it('lets the buyer pay an accepted order through Stripe Checkout', async () => {
  me = buyer
  renderAt('/orders/7')

  fireEvent.click(
    await screen.findByRole('button', { name: 'Pay now · 150 lei' }),
  )

  await vi.waitFor(() =>
    expect(assign).toHaveBeenCalledWith('https://checkout.stripe.test/cs_1'),
  )
})

it('tells the buyer a cancelled checkout can be tried again', async () => {
  me = buyer
  renderAt('/orders/7?payment=cancelled')

  expect(await screen.findByText(/payment was cancelled/)).toBeTruthy()
  expect(screen.getByRole('button', { name: 'Pay now · 150 lei' })).toBeTruthy()
})

it('shows both parties that the payment is held, and lets the seller deliver', async () => {
  order = orderWith('Paid', { payment: 'Held' })
  renderAt('/orders/7')

  expect(await screen.findByText(/Payment held by HireNow/)).toBeTruthy()
  const submit = screen.getByRole('button', { name: 'Mark as delivered' })
  expect((submit as HTMLButtonElement).disabled).toBe(true)

  fireEvent.change(screen.getByLabelText(/Message for the buyer/), {
    target: { value: 'Here are your logos.' },
  })
  fireEvent.change(screen.getByLabelText(/Link to the work/), {
    target: { value: 'https://drive.test/logos' },
  })
  fireEvent.click(submit)

  await vi.waitFor(() => {
    const call = calls.find((c) => c.path === '/seller/orders/7/deliver')
    expect(call?.method).toBe('POST')
    const form = call?.body as FormData
    expect(form.get('message')).toBe('Here are your logos.')
    expect(form.get('link')).toBe('https://drive.test/logos')
  })
})

it('lets the buyer approve a delivery and release the payment', async () => {
  me = buyer
  order = orderWith('Delivered', {
    payment: 'Held',
    delivery: {
      message: 'Here are your logos.',
      link: 'https://drive.test/logos',
      fileName: 'logos.zip',
      fileSize: 2048,
      deliveredAt: '2026-12-05T10:00:00Z',
      autoCompleteAt: '2026-12-08T10:00:00Z',
    },
  })
  renderAt('/orders/7')

  expect(await screen.findByText('Here are your logos.')).toBeTruthy()
  expect(
    screen.getByRole('button', { name: 'Download logos.zip (2 KB)' }),
  ).toBeTruthy()
  fireEvent.click(
    screen.getByRole('button', { name: 'Approve and release payment' }),
  )

  await vi.waitFor(() =>
    expect(
      calls.some(
        (c) => c.method === 'POST' && c.path === '/me/orders/7/approve',
      ),
    ).toBe(true),
  )
})

it('shows a pending payout after completion until the transfer succeeds', async () => {
  order = orderWith('Completed', { payment: 'PayoutPending' })
  renderAt('/orders/7')

  expect(await screen.findByText(/Payout pending/)).toBeTruthy()
})

it('shows the API’s validation message next to the field', async () => {
  order = orderWith('Paid', { payment: 'Held' })
  // ASP.NET sends validation errors as application/problem+json.
  deliverResponse = () =>
    new Response(
      JSON.stringify({
        errors: {
          link: [
            'Enter a full web address that starts with http:// or https://.',
          ],
        },
      }),
      { status: 400, headers: { 'Content-Type': 'application/problem+json' } },
    )
  renderAt('/orders/7')

  fireEvent.change(await screen.findByLabelText(/Message for the buyer/), {
    target: { value: 'Done' },
  })
  fireEvent.change(screen.getByLabelText(/Link to the work/), {
    target: { value: 'ftp://drive.test/logos' },
  })
  fireEvent.click(screen.getByRole('button', { name: 'Mark as delivered' }))

  expect(
    await screen.findByText(
      'Enter a full web address that starts with http:// or https://.',
    ),
  ).toBeTruthy()
})
