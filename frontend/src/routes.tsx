import type { RouteObject } from 'react-router'
import { AppLayout } from './components/AppLayout'
import { RequireRole } from './features/auth/RequireRole'
import { AdminPage } from './pages/AdminPage'
import { BuyerPage } from './pages/BuyerPage'
import { EditListingPage } from './pages/EditListingPage'
import { HomePage } from './pages/HomePage'
import { MyListingsPage } from './pages/MyListingsPage'
import { NewListingPage } from './pages/NewListingPage'
import { SellerPage } from './pages/SellerPage'
import { SellerProfilePage } from './pages/SellerProfilePage'
import { ServicePage } from './pages/ServicePage'
import { ProfilePage } from './pages/ProfilePage'
import { ChatPage } from './pages/ChatPage'
import { DevMePage } from './pages/DevMePage'
import { PayoutsPage } from './pages/PayoutsPage'
import { SellerRequestsPage } from './pages/SellerRequestsPage'
import { MyOrdersPage } from './pages/MyOrdersPage'
import { OrderDetailPage } from './pages/OrderDetailPage'
import { ServicesPage } from './pages/ServicesPage'
import { SavedServicesPage } from './pages/SavedServicesPage'
import { SellerTermsPage } from './pages/SellerTermsPage'
import { TermsPage } from './pages/TermsPage'
import { OrderPage } from './pages/OrderPage'
import { FeedServicesPage } from './pages/FeedServicesPage'

export const routes: RouteObject[] = [
  ...(import.meta.env.DEV ? [{ path: '/dev/me', element: <DevMePage /> }] : []),
  {
    element: <AppLayout />,
    children: [
      { path: '/', element: <HomePage /> },
      { path: '/sellers/:id', element: <SellerProfilePage /> },
      { path: '/services/:id', element: <ServicePage /> },
      { path: '/services', element: <ServicesPage /> },
      { path: '/terms', element: <TermsPage /> },
      { path: '/chat/:conversationId?', element: <ChatPage /> },
      { path: '/orders/:orderId', element: <OrderPage /> },
      {
        element: <RequireRole role="Seller" />,
        children: [
          { path: '/seller', element: <SellerPage /> },
          { path: '/seller/listings', element: <MyListingsPage /> },
          { path: '/seller/listings/new', element: <NewListingPage /> },
          { path: '/seller/listings/:id/edit', element: <EditListingPage /> },
          { path: '/seller/requests', element: <SellerRequestsPage /> },
          { path: '/seller/terms', element: <SellerTermsPage /> },
          { path: '/seller/payouts', element: <PayoutsPage /> },
        ],
      },
      {
        element: <RequireRole role="Buyer" />,
        children: [
          { path: '/buyer', element: <BuyerPage /> },
          { path: '/buyer/saved-services', element: <SavedServicesPage /> },
          { path: '/buyer/feed', element: <FeedServicesPage /> },
        ],
      },
      {
        element: <RequireRole role="Admin" />,
        children: [{ path: '/admin', element: <AdminPage /> }],
      },
      {
        children: [
          { path: '/profile/:id?', element: <ProfilePage /> },
          { path: '/orders', element: <MyOrdersPage /> },
          { path: '/orders/:id', element: <OrderDetailPage /> },
        ],
      },
    ],
  },
]
