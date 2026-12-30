# Stripe locally

Payouts (HN-20), payments (HN-21) and paying the seller after delivery (HN-22) use Stripe Connect in test mode. Test mode is free and moves no real money. You need this setup only to try those flows. Everything else, including `dotnet test`, runs without it. In Development the sample sellers (`seller` and Rita) get a made-up payout account, so they can accept requests without Stripe. Transfers to them won't work, so use a newly registered seller to try real payouts.

## One-time setup

1. Create a Stripe account, then a sandbox for HireNow (account switcher → **Sandboxes**). Under **Connect → Get started**, choose **Marketplace** and fill in the platform name and branding. Then open **Settings → Connect → Platform profile** and set **Funds flow** to **Separate charges and transfers**, **Refunds and chargebacks liability** (or **Negative balance liability**) to **Platform**, **Stripe fee collection** to **Platform** and **Dashboard experience** to **Express Dashboard**. Without this, **Set up payouts** fails with "You tried to create a connected account with your platform as the losses collector".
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

Sellers set up payouts on **Seller area → Payouts** (`/seller/payouts`). After onboarding, Stripe sends them back to `/seller/payouts?payouts=done`, and the page checks every few seconds until the account is Active. If the onboarding link has expired, Stripe sends them to `/seller/payouts?payouts=expired`, and the page asks for a new link and opens it straight away.

After Checkout, the buyer returns to `/orders/{id}?payment=success`. The page checks the order every 2 seconds, then every 15 seconds after about 40 seconds. Payment and withdrawal actions stay hidden while the page waits for confirmation. A cancelled checkout returns to `?payment=cancelled`, where **Pay now** works again.

### Checkout completed but the order is still Accepted

Check the payment listener for a `200` response from `/webhooks/stripe`. If it shows `400`, compare the listener's signing secret with `STRIPE_WEBHOOK_SECRET` in your local `.env`. Keep both values private. After correcting the setting, run `docker compose up -d --no-deps --force-recreate api` to reload it. Restarting the existing container keeps the old value.

If Stripe already shows the payment as paid, avoid submitting another payment. Previously missed events need to be delivered again. Successful confirmation moves the order to Paid. Completion follows delivery and approval.

## Delivery and paying the seller (HN-22)

1. On a Paid order, the seller fills in **Deliver your work**: a message, plus a file up to 20 MB, a link, or both. The order moves to Delivered. The file is stored in SQL Server, in the `OrderDeliveries` table, so no extra storage service is needed. Only the buyer and the seller can download it.
2. The buyer clicks **Approve and release payment**. The order moves to Completed, and the API sends a Stripe Transfer of the price minus the platform fee to the seller's connected account.
3. If the buyer doesn't answer within 3 days, the daily job completes the order and pays the seller.
4. If a transfer fails, the order shows **Payout pending**. The failure is logged, and the daily job tries again until it works. A transfer is never sent twice: each order has one transfer group in Stripe (`order-{id}`), and the API looks for an existing transfer before it creates one.

The platform fee is `Payments:PlatformFeePercent` in `appsettings.json`, 10 by default. In test mode it is simulated money: on a 150 lei order, the seller gets 135 lei and HireNow keeps 15.

### The daily job

`POST /jobs/auto-complete-orders` completes old deliveries and retries pending payouts. It needs the header `X-Job-Key` with the value of `Jobs:Key`. With no key configured, the job is switched off and always answers 401.

Locally, `appsettings.Development.json` sets a development-only key, so you can run the job by hand:

```
curl -X POST http://localhost:5000/jobs/auto-complete-orders -H "X-Job-Key: local-dev-jobs-key"
```

In production, store a long random key in Secret Manager as `Jobs__Key`, and create the Cloud Scheduler job in Sprint 5. Cloud Scheduler includes 3 free jobs per billing account, so this one costs nothing:

```
gcloud scheduler jobs create http hirenow-auto-complete   --schedule="0 3 * * *" --time-zone="Europe/Bucharest"   --uri="https://<api>/jobs/auto-complete-orders" --http-method=POST   --headers="X-Job-Key=<the key from Secret Manager>"
```

Never commit the production key or paste it into chat.

## Production

Set these in Secret Manager or the Cloud Run environment:

- `Stripe__SecretKey`: the restricted or secret key of the live account (test mode for this project).
- `Stripe__WebhookSecret`: the signing secret of the webhook endpoint for `checkout.session.completed` and `checkout.session.async_payment_succeeded`.
- `Stripe__ThinWebhookSecret`: the signing secret of the event destination for `v2.core.account[configuration.recipient].capability_status_updated`. Stripe sends thin events to a separate destination with its own secret.
- `Frontend__BaseUrl`: where Stripe sends people back, for example the Firebase Hosting URL.
- `Jobs__Key`: the key Cloud Scheduler sends to the daily job. See [The daily job](#the-daily-job).

Both point at `https://<api>/webhooks/stripe`.

## Trying the flow

- **Seller:** `POST /me/payouts/onboarding-link` returns a Stripe onboarding URL. In test mode, use the test phone number `000 000 0000`, the SMS code `000000`, and the test bank account Stripe offers. `GET /me/payouts` then returns `Active`, and the seller can accept requests.
- **Buyer:** prices must be between 2 and 999,999 lei, the range Stripe can charge in RON. On an Accepted order, `POST /me/orders/{id}/checkout` returns a Checkout URL. Pay with card `4242 4242 4242 4242`, any future date and any CVC. Once the webhook arrives, the order is Paid.

- **Delivery:** as the seller, open the paid order, add a message and a link or file, and click **Mark as delivered**. As the buyer, click **Approve and release payment**. The transfer appears in the Stripe Dashboard under **Connect → Transfers**. Use a newly registered seller, because the sample sellers' payout accounts are made up and transfers to them fail (the order then shows Payout pending).

Prices are stored in whole lei and charged in RON. The money stays on the platform's Stripe balance until the buyer approves the delivery, or the order completes on its own.
