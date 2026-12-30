# HN-27: one-to-one chat

The existing `Conversation` and `ChatMessage` models and
`AddConversationsAndChatMessages` migration store chat in SQL Server. The API
applies migrations automatically in Development.

## API

All chat requests require a Keycloak access token for `hirenow-api`.

| Request | Behavior |
| --- | --- |
| `POST /conversations` with `{ "sellerId": "<Keycloak sub>" }` | Buyers start or reopen a conversation with another user who has a profile or published service. Returns its `id`, `buyerId`, and `sellerId`. |
| `GET /conversations` | Lists only the current user's conversations, newest activity first, with participant name, last message and unread count. Participant IDs are included for matching a conversation from an order. |
| `GET /conversations/{id}/messages?limit=30&before=<message-id>` | Returns `{ items, nextBefore }`. Each page is chronological; `nextBefore` is the cursor for older messages, or null. Limits are clamped to 1–100. Unknown conversations/cursors and nonparticipants get 404. |
| `POST /conversations/{id}/read` with `{ "throughMessageId": "<message-id>" }` | Marks incoming messages and their notifications read through that message. Newer arrivals remain unread. |

The authorized SignalR hub is at `/hubs/chat`:

- Invoke `SendMessage(conversationId, content)` to send text. Content is trimmed
  and must contain 1–2000 characters.
- Listen for `ReceiveMessage`. The payload is
  `{ id, conversationId, senderId, content, sentAt, readAt }`, with UTC timestamps.
- `SendMessage` also returns that payload. The frontend deduplicates by message ID.
- Listen for `MessagesRead`: `{ conversationId, messageIds, readAt }`. The sender's connections receive this after the recipient acknowledges messages. Outgoing messages show “Sent” or “Seen”; read timestamps also come back with persisted history.
- Invoke `SetActiveConversation(conversationId)` while viewing the bottom of a conversation, or pass null when leaving it or hiding the tab. Only participants may activate a conversation. Message notifications are suppressed while any recipient connection is viewing that chat; message read state is still persisted separately.
- The service checks participation and saves the message before the hub sends it
  to both participants' connections. The sender ID comes from authentication.

`MapInboundClaims` stays disabled. `KeycloakUserIdProvider` explicitly uses `sub`
as SignalR's user identifier, matching REST and the stored participant IDs.
The JWT handler accepts `access_token` query parameters only under `/hubs/chat`,
which supports browser WebSocket/SSE authentication. The client refreshes its
Keycloak token before connecting, reconnects automatically, and reloads history
after reconnection. CORS permits credentials from the configured frontend origins.
Connections close when authentication expires; subsequent connection attempts
use the token callback again. Failed initial connections and fully closed
connections retry after 10 seconds, in addition to SignalR's automatic reconnect
handling. The chat screen also offers a manual reconnect button.
See [Microsoft's SignalR authentication documentation](https://learn.microsoft.com/en-us/aspnet/core/signalr/authn-and-authz?view=aspnetcore-10.0).

## Try it locally

1. Run `docker compose up --build -V` to install the SignalR client in the
   frontend container and start the updated API.
2. Sign in as `seller` and publish a service under **My services**, or save your
   profile. The authenticated `GET /me` response contains your Keycloak user ID.
3. In a separate browser session (for example, a private window), sign in as
   `buyer`. Open the seller's service page at `/services/<service-id>` or profile
   at `/sellers/<seller-user-id>` and choose **Contact seller**. This creates or
   reopens the conversation and opens `/chat/<conversation-id>`. No message is
   sent until the buyer types one and chooses **Send**.
4. As the seller, open **Chat** in the navigation. The buyer-created conversation
   is available from `GET /conversations` even before its first message. Send a
   message as the buyer; the seller receives it live and can reply. If the seller's
   list was already loaded before creation, refresh it or send the first message
   to trigger its refresh; conversation creation itself has no hub event.
5. Send messages in both directions. Refresh either window to confirm history
   is retained. Choosing **Contact seller** again reopens the same conversation,
   including when contacting the seller from a different service.

Use the development user password configured in `.env`. No extra authentication
setup is required. A seller with a published service can receive messages even
without a saved profile. The button is shown only to buyers contacting another
user; the backend also requires the Buyer role when starting a conversation.

If your Keycloak volume predates the fixed user IDs in the realm seed, the
sample listings may belong to a different ID than the account you sign in with.
For a two-account demo, use the seller ID returned by `GET /me` and that account's
own profile or published services. The sample-only seller Rita has no login account.

## HN-33: in-app notifications

The authenticated app shell owns one SignalR connection per tab, shared by chat
and the notification bell. It stays connected across page navigation and retries
failed initial connections. Reconnecting refreshes the newest history page,
conversation summaries, notifications and order/request queries from REST.

## Frontend data flow and HTTP requests

`AppLayout` mounts `RealtimeProvider` for the authenticated account and displays
`NotificationBell`. `RealtimeContext` exposes connection status, reconnect,
send-message and active-conversation operations. The connection is stopped and
its local state reset when the account changes or the provider unmounts.

`useChat` fetches saved messages with an infinite query, 30 per page. Live messages
are kept in a separate React Query cache entry; its disabled query does not make
HTTP requests. `mergeMessages` combines both sources by message ID, preserves
known read timestamps, and sorts by UTC timestamp and then ID. Timestamp strings
retain the server's fractional-second precision rather than truncating to
JavaScript milliseconds.

SignalR does not eliminate per-message HTTP requests in this implementation:

| Trigger | Frontend behavior |
| --- | --- |
| `ReceiveMessage` | Merge the message into the live cache and invalidate conversation summaries (`GET /conversations`); this handler does not reload message history. |
| `MessagesRead` | Update matching messages in both live and paginated caches immediately, then invalidate that conversation's message history. |
| `ReceiveNotification` | Invalidate notification, conversation, request and order queries. The bell uses REST data rather than inserting the event payload directly. |
| `NotificationsRead` | Invalidate notification and conversation queries for the user's connected tabs, including the tab that performed the action. Its payload is null. |
| Viewing the newest messages | Send `POST /conversations/{id}/read` through the newest displayed message, then invalidate conversation and notification queries on success. Repeated acknowledgments of the same boundary are avoided. |
| Initial connection or reconnection | Restore the active-conversation report, reset live/history caches, and refresh summaries, notifications, requests and orders. Active history starts again from the newest page. |

Invalidation normally refetches active, enabled queries; inactive or disabled
queries are marked stale instead. Requests can overlap or be deduplicated, so
there is no fixed one-request-per-message count. History can also refetch under
React Query's normal stale-query behavior, such as window focus. There is no
periodic chat polling configured.

`Chat` renders authentication checks, the summary sidebar and the selected
`MessageThread`. Switching conversations resets the thread's draft and sending
state. The thread reports activity and acknowledges messages only after history
loads successfully, while the tab is visible and within 48 pixels of the bottom.
Scrolling away, hiding the tab or leaving the thread clears its active report.
This reports a viewing boundary, not individual message visibility or window-focus
proof. Read-request and send failures expose retry/error UI; a failed send keeps
the draft.

The notification count is fetched while the bell is mounted; the paginated list
is enabled only while its popover is open. Clicking a notification marks it read
if needed and follows its server-provided link. Mark-all-read uses the newest
loaded notification ID as its boundary.

## Notification API and order links

| Request | Behavior |
| --- | --- |
| `GET /notifications?limit=30&before=<notification-id>` | Lists only the current user's notifications, newest first. The default limit is 30, clamped to 1–100. |
| `GET /notifications/unread-count` | Returns `{ count }`. |
| `POST /notifications/{id}/read` | Marks one owned notification read; other users' IDs return 404. |
| `POST /notifications/read-all` with `{ "throughId": 123 }` | Marks notifications through the newest displayed ID read, including older pages. Later arrivals stay unread. |

Notifications contain `id`, `type`, `title`, `body`, `link`, `conversationId`,
`orderId`, `createdAt` and `readAt`. UTC dates and internal links are generated
by the server. `ReceiveNotification` delivers this payload; `NotificationsRead`
tells the user's other tabs to refresh their badges.

Current publishers cover new messages, new service requests, accepted/declined
requests and withdrawn requests. `NotificationService.AddForOrder` and
`AddForMessage` stage notifications in the same DbContext as the business change;
the existing save commits both. Publish only after a successful save. Live
delivery failure does not roll back saved data; REST restores state on reconnect.
Payment, delivery, completion and followed-seller events can use the same service
when those features are implemented.

The bell offers recent history, individual read actions and mark-all-read. Opening
a chat acknowledges messages only while the tab is visible and the thread is at
the bottom. Bell read actions do not mark unseen chat messages read. Chat history
uses a “Load older messages” button and preserves the scroll position. Orders link
to the existing buyer/seller conversation. If none exists, only the buyer sees
the existing “Contact seller” action, which uses `POST /conversations`. Sellers
can reply after the buyer starts a conversation. There is no separate order-chat
creation endpoint or order metadata in the chat sidebar.

`/orders/:orderId` renders `OrderPage` and `OrderDetail`; `useOrder` fetches the
existing `GET /me/orders/{id}` endpoint, which authorizes the order participant.
The page shows order details without adding order-state actions. `OrderChatButton`
matches `buyerId` and `sellerId` against the user's conversation summaries. Both
participants can open an existing conversation; otherwise the buyer reuses
`ChatButton`, and the seller sees that the buyer has not started a conversation.
Conversations belong to the buyer/seller pair, not an individual order: multiple
orders between the same pair open the same chat. Buyer request cards also expose
a `View order` link, and order notifications link to `/orders/{id}`.

`AddChatReadStateAndNotifications` adds the notification table, message read
timestamps and query indexes. Existing migrations still run automatically in
Development. Apply migrations through the normal deployment process elsewhere.

Active-chat tracking uses the same process lifetime as the existing SignalR hub.
Multiple API instances need shared SignalR routing and activity tracking before
enabling this deployment mode; session affinity alone does not broadcast between
instances. No new hosting service or backplane is introduced here.

## Verification

Run `dotnet test` from `backend/`, and `npm test`, `npm run lint` and
`npm run build` from `frontend/` (use `npm.cmd` if PowerShell blocks `npm.ps1`).
`NotificationEndpointTests` has four focused cases: private/readable order
notifications, message read state and unread counts, cursor pagination with equal
timestamps, and buyer-only creation followed by actual seller-to-buyer SignalR
message/notification delivery. `ChatEndpointTests` checks starting and reopening
the same conversation. The model consistency test checks the EF Core model against
the migration snapshot. These tests do not currently cover active-chat suppression
or bounded notification read-all behavior.

The frontend chat/notification suite (`Messaging.test.tsx`) was removed. Remaining
frontend tests are not automated coverage of messaging, read receipts or order-chat
integration. Verify these manually with two browser sessions:

1. Navigate away from chat and send a message from the other account. Confirm the
   bell and chat unread badge update without opening chat.
2. Open the thread and view its bottom. Confirm incoming unread counts clear and
   the sender sees `Seen`; hide the recipient tab or scroll away and confirm new
   messages remain unread and create notifications.
3. Load older messages and confirm chronological order, no duplicates, and a
   stable scroll position. Disconnect/reconnect and confirm missed messages load.
4. Mark one notification read and use mark-all-read. Confirm bell actions do not
   mark chat messages read, and notifications beyond the supplied boundary remain
   unread.
5. Open an order as each participant. Confirm both can open an existing chat, only
   the buyer can start one, and another order for that pair opens the same chat.
