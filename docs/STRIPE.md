# Stripe locally

Payouts (HN-20) and payments (HN-21) use Stripe Connect in test mode. You need this setup only to try those flows. Everything else, including `dotnet test`, runs without it. In Development the sample sellers (`seller` and Rita) get a made-up payout account, so they can accept requests without Stripe. Transfers to them won't work, so use a newly registered seller to try real payouts.

## One-time setup

1. Create a Stripe account, then a sandbox for HireNow (account switcher → **Sandboxes**). Under **Connect → Get started**, choose **Marketplace** and fill in the platform name and branding.
2. Install the Stripe CLI, for example `npm i -g @stripe/cli`.
3. Copy the sandbox's secret key from **Developers → API keys**, and print your webhook signing secret:

   ```
   stripe listen --api-key <sk_test_...> --print-secret
   ```

4. Store both, from `backend/`:

   ```
   dotnet user-secrets set "Stripe:SecretKey" "<sk_test_...>" --project src/HireNow.Api
   dotnet user-secrets set "Stripe:WebhookSecret" "<whsec_...>" --project src/HireNow.Api
   ```

   With Docker Compose, put them in `.env` as `STRIPE_SECRET_KEY` and `STRIPE_WEBHOOK_SECRET` instead.

Never paste the secret key into chat, an issue or a commit. If it leaks, roll it under **Developers → API keys**.

## Forwarding webhooks

Stripe tells the API about payments and seller accounts through `POST /webhooks/stripe`. While you test, keep two listeners running, in two terminals. One CLI process can't forward Stripe's two event formats to the same URL.

```
stripe listen --api-key <sk_test_...> --forward-to localhost:5000/webhooks/stripe --events checkout.session.completed,checkout.session.async_payment_succeeded
stripe listen --api-key <sk_test_...> --forward-to localhost:5000/webhooks/stripe --events "v2.core.account[configuration.recipient].capability_status_updated"
```

The first sends payments, which move an order from Accepted to Paid. The second sends seller account changes, which move payouts between Pending and Active. If the second isn't running, the status still updates when the seller asks for it (`GET /me/payouts`).

## Return pages

After onboarding, Stripe sends the seller to `/seller?payouts=done`. If the onboarding link has expired, it sends them to `/seller?payouts=expired`, and that page should call `POST /me/payouts/onboarding-link` again and redirect to the new link. After Checkout, the buyer lands back on the order page, `/orders/{id}?payment=success` (or `payment=cancelled`). The seller URLs are stand-ins until a payouts page exists; all of them are built in `PaymentService`.

## Production

Set these in Secret Manager or the Cloud Run environment:

- `Stripe__SecretKey`: the restricted or secret key of the live account (test mode for this project).
- `Stripe__WebhookSecret`: the signing secret of the webhook endpoint for `checkout.session.completed` and `checkout.session.async_payment_succeeded`.
- `Stripe__ThinWebhookSecret`: the signing secret of the event destination for `v2.core.account[configuration.recipient].capability_status_updated`. Stripe sends thin events to a separate destination with its own secret.
- `Frontend__BaseUrl`: where Stripe sends people back, for example the Firebase Hosting URL.

Both point at `https://<api>/webhooks/stripe`.

## Trying the flow

- **Seller:** `POST /me/payouts/onboarding-link` returns a Stripe onboarding URL. In test mode, use the test phone number `000 000 0000`, the SMS code `000000`, and the test bank account Stripe offers. `GET /me/payouts` then returns `Active`, and the seller can accept requests.
- **Buyer:** prices must be between 2 and 999,999 lei, the range Stripe can charge in RON. On an Accepted order, `POST /me/orders/{id}/checkout` returns a Checkout URL. Pay with card `4242 4242 4242 4242`, any future date and any CVC. Once the webhook arrives, the order is Paid.

Prices are stored in whole lei and charged in RON. The money stays on the platform's Stripe balance until the buyer approves the delivery (HN-22).
