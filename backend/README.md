# Backend database setup

## Build and test

From the `backend` directory, build the full solution and run its unit tests:

```powershell
dotnet build Shop.slnx
dotnet test Shop.slnx
```

The solution includes focused tests for domain calculations and the catalog
application query handler. These tests do not require a running SQL Server.

The API uses SQL Server with Entity Framework Core. The initial migration creates
the catalog, categories, customer accounts, authentication tokens, carts, and
orders. Categories and sample products are seeded by the migration; the demo
Admin account is seeded when the API starts in Development.

## Local development

Prerequisites: SQL Server running locally and the .NET 8 SDK.

The checked-in Development connection string targets a local default SQL Server
instance and uses Windows Integrated Authentication. Override it when your
instance differs:

```powershell
$env:ConnectionStrings__CommerceDb = "Server=localhost;Database=CommerceDb;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;MultipleActiveResultSets=True"
```

Start the API with the Development environment to apply pending migrations
automatically. This is enabled only in Development through
`Database:ApplyMigrationsOnStartup`; production deployments should apply and
review migrations as a separate release step.

Production startup requires `Cors:AllowedOrigins` to contain exact HTTPS
storefront origins and refuses localhost or non-HTTPS origins. Credentialed
requests are limited to those origins. Production also requires
`DataProtection:KeysPath` to point to a durable shared directory for the
protected guest-cart cookie key ring, and refuses automatic migrations. Mount
persistent shared storage at that path for container deployments; all API
replicas must use the same key ring. Configure these through deployment settings,
not checked-in secrets. Development-only sample Admin seeding is disabled outside
Development; there is no simulated payment-success path. Online payments
require explicit Razorpay configuration. The API limits sign-in and
registration requests and exposes `/health/live` and `/health/ready` probes.
For Azure App Service/Container Apps settings, use indexed array keys such as
`Cors__AllowedOrigins__0=https://shop.example.com` and set
`DataProtection__KeysPath=/mnt/marketmate-data-protection` to a mounted, durable
shared volume. Restrict access to the key-ring files and protect the volume at rest.
Set `AllowedHosts` to the API hostname(s), and configure the SQL connection
with `Encrypt=True;TrustServerCertificate=False`. Production also requires
`Frontend:BaseUrl` to be the HTTPS storefront URL and SMTP settings
(`Email:Smtp:Host`, `Email:Smtp:Port`, `Email:Smtp:FromAddress`,
`Email:Smtp:EnableSsl=true`, and optional username/password) to deliver
transactional messages. Keep SMTP credentials in the deployment secret store.
The notification worker drains a SQL outbox, retries failed sends with bounded
exponential backoff, and retains per-attempt delivery logs. Delivery is
at-least-once: an SMTP server accepting a message immediately before a worker
crash can result in a duplicate on retry. Notification templates are seeded and
can be managed by Admins; sender credentials are configuration-only and are
never exposed through the API. Configure `Returns:WindowDays` (default 30) to
set the post-delivery return window.

Product image uploads currently use local disk storage in Development only.
Files are stored under `ProductImages:LocalPath` (default:
`App_Data/product-images`) and are restricted to JPEG, PNG, and WebP uploads
up to 5 MB each. This storage is not shared or durable for multi-instance
production deployments; configure a managed object-storage provider before
enabling image uploads in production.

## Create or apply migrations

Run these commands from the `backend` directory:

```powershell
dotnet tool restore
dotnet tool run dotnet-ef migrations add MigrationName --project src/Shop.Infrastructure --startup-project src/Shop.WebApi --output-dir Persistence/Migrations
dotnet tool run dotnet-ef database update --project src/Shop.Infrastructure --startup-project src/Shop.WebApi
```

`ConnectionStrings__CommerceDb` can be used to supply the target connection to
both the API and EF tooling. Inspect generated migration files before applying
them to a shared or production database.

The seeded demo Admin credentials are `admin@shop.local` / `Password123!`.
Customer passwords are stored as PBKDF2 hashes; bearer tokens are stored hashed
in the database and expire after seven days.

New customer accounts must verify their email before signing in. Verification
links expire after 24 hours; password-reset links expire after one hour and
invalidate existing sessions when used. Email changes remain pending until a
single-use verification link is used. The migration backfills normalized
email addresses, preserves access for existing accounts by marking them
verified, and initializes existing active products as published.

Products can define up to 100 named variants with optional price/discount
overrides and independent stock. Cart lines preserve the selected variant;
checkout revalidates the current price and availability, atomically reserves
stock for 30 minutes for online payment (cash-on-delivery stock is committed),
and records immutable product/variant name, SKU, unit-price, discount, coupon
allocation, tax, seller, and currency snapshots on order lines.
The `AddPaymentsAndOrderSnapshots` migration backfills historical unit prices
from their recorded line price; older per-line discounts and tax allocations
cannot be reconstructed exactly. Eligible unpaid-order cancellation restores
the corresponding inventory once. Stock adjustments, checkout reservations,
reservation expiry, and cancellation are recorded in the stock movement ledger.
The Admin low-stock endpoint reports product or variant SKUs at or below the
requested threshold. Reservation expiry runs in the API host once per minute.
Product variants are soft-deactivated to preserve cart/order references.

## Marketplace API endpoints

All endpoints are versioned under `/api/v1`.

| Method | Endpoint | Access | Purpose |
|---|---|---|---|
| `GET` | `/api/v1` | Public | API and module discovery |
| `GET` | `/api/v1/status` | Public | Operational API and database status |

| Method | Endpoint | Access | Purpose |
|---|---|---|---|
| `GET` | `/categories` | Public | List active categories |
| `GET` | `/categories/{slug}/products?page=1&pageSize=12` | Public | Browse a category |
| `GET` | `/catalog/search?q=&sortBy=&minPrice=&maxPrice=&brand=&minDiscount=&minRating=&categoryId=&inStockOnly=&page=1&pageSize=12` | Public | Search, filter, and sort products |
| `GET` | `/catalog/brands` | Public | List brands available in the active catalog |
| `GET` | `/catalog/featured` | Public | Featured products |
| `GET` | `/catalog/{idOrSlug}` | Public | Product details |
| `GET/PATCH` | `/auth/me` | Signed-in | Read or update the current profile |
| `POST` | `/auth/logout` | Signed-in | Revoke the current bearer token |
| `POST` | `/auth/register` | Public | Create an account and send an email verification link |
| `POST` | `/auth/verify-email` | Public | Verify an account using a single-use token |
| `POST` | `/auth/change-email` | Signed-in | Request an email change; sends verification to the new address |
| `POST` | `/auth/verify-email-change` | Public | Complete an email change using a single-use token |
| `POST` | `/auth/resend-verification` | Public | Resend verification instructions with a generic response |
| `POST` | `/auth/forgot-password` | Public | Send a generic password-reset response |
| `POST` | `/auth/reset-password` | Public | Reset a password using a single-use token |
| `GET` | `/cart?customerId={id}` | Public/guest | Read an active cart |
| `POST` | `/cart/items` | Public/guest | Add an item |
| `PUT/DELETE` | `/cart/items/{itemId}` | Public/guest | Change quantity or remove an item |
| `DELETE` | `/cart?customerId={id}` | Public/guest | Empty a cart |
| `POST` | `/cart/merge` | Signed-in | Merge a guest cart into the account cart |
| `POST` | `/pricing/quote` | Guest or signed-in | Calculate current coupon, shipping, tax, and order totals |
| `POST` | `/checkout/quote` | Guest or signed-in | Alias for a current price quote |
| `POST` | `/checkout/validate` | Guest or signed-in | Validate destination, cart availability, delivery option, coupon, and totals |
| `POST` | `/coupons/validate` | Guest or signed-in | Validate a coupon and return the current price quote |
| `GET` | `/shipping/options?countryCode=US&currency=USD` | Public | List active delivery methods available for a destination |
| `GET` | `/wishlist` | Customer | Read the account wishlist |
| `POST` | `/wishlist/items` | Customer | Save a published product |
| `DELETE` | `/wishlist/items/{productId}` | Customer | Remove a saved product |
| `POST` | `/wishlist/merge` | Customer | Merge browser-saved products into the account wishlist |
| `GET/POST` | `/account/addresses` | Customer | List or save up to 10 delivery addresses |
| `PUT/DELETE` | `/account/addresses/{addressId}` | Address owner | Update or delete a saved address |
| `POST` | `/orders` | Public/guest or signed-in | Place an order |
| `GET` | `/orders?customerId={id}` | Public/guest or signed-in | List guest orders or the signed-in user's orders |
| `GET` | `/orders/{id}` | Owner or Admin | Read order details |
| `GET` | `/orders/{id}/shipments` | Owner or Admin | Read seller shipment allocations, tracking, and status history |
| `POST` | `/orders/{id}/cancel` | Owner | Cancel an eligible order |
| `GET/POST` | `/returns` | Customer | List return requests or request a return for delivered order items |
| `GET` | `/returns/{id}` | Return owner | Read a return decision, inspection, refund, and status timeline |
| `POST` | `/payments` | Public/guest or signed-in | Create or resume the Razorpay payment link for an order |
| `GET` | `/payments/{id}` | Owner or Admin | Read payment status and transaction history |
| `POST` | `/payments/razorpay/confirm` | Public callback | Verify Razorpay's signed hosted-checkout callback |
| `POST` | `/payments/webhooks/razorpay` | Razorpay webhook | Verify and deduplicate provider events |
| `GET` | `/admin/payments` | Admin | List recent payments, transactions, and refunds |
| `POST` | `/admin/payments/{id}/refund` | Admin | Request a full or partial Razorpay refund |
| `POST` | `/admin/payments/reconciliation` | Admin | Reconcile recent payment links with Razorpay |
| `GET/POST` | `/admin/categories` | Admin | List or create categories |
| `PUT/DELETE` | `/admin/categories/{id}` | Admin | Update or remove a category |
| `GET/POST` | `/admin/products` | Admin | List or create catalog products |
| `PUT/DELETE` | `/admin/products/{id}` | Admin | Update or remove a product |
| `POST` | `/admin/products/{id}/publish` | Admin | Publish a draft or archived product |
| `POST` | `/admin/products/{id}/archive` | Admin | Archive a product from customer-facing catalog results |
| `POST` | `/admin/products/{id}/images` | Admin (Development only) | Upload up to 10 local JPEG, PNG, or WebP images |
| `PUT/DELETE` | `/admin/products/{id}/images/{imageId}` | Admin | Reorder, update alt text, or remove a managed image |
| `GET` | `/catalog/images/{imageId}` | Public | Read a managed product image |
| `POST` | `/admin/products/{id}/variants/{variantId}/inventory` | Admin | Adjust stock for an individual variant |
| `GET` | `/admin/orders` | Admin | List all orders |
| `PATCH` | `/admin/orders/{id}/status` | Admin | Update order status |
| `PATCH` | `/admin/orders/{id}/shipments/{shipmentId}` | Admin | Update a seller shipment's status and tracking |
| `POST` | `/admin/orders/{id}/shipments/{shipmentId}/split` | Admin | Split a processing shipment's item quantities into a new shipment |
| `POST` | `/admin/inventory/adjustments` | Admin | Adjust product inventory |
| `GET` | `/admin/inventory/low-stock?threshold=5&limit=100` | Admin | List product and variant SKUs at or below the stock threshold |
| `GET` | `/admin/inventory/movements?productId=&productVariantId=&page=1&pageSize=50` | Admin | Read the stock movement ledger |
| `POST` | `/shipping/webhooks/{provider}` | Configured carrier | Apply a signed, deduplicated carrier shipment event |
| `GET` | `/admin/audit-logs?page=1&pageSize=25&action=&entityType=` | Admin | Read paginated audit activity |
| `GET` | `/admin/dashboard` | Admin | Read store metrics, revenue, order statuses, low-stock products, and recent reviews |
| `PATCH` | `/admin/reviews/{reviewId}/visibility` | Admin | Hide or republish a customer review |
| `GET` | `/admin/returns?page=1&pageSize=25` | Admin | List return requests for review and inspection |
| `PATCH` | `/admin/returns/{id}/decision` | Admin | Approve or reject a return with a decision note |
| `POST` | `/admin/returns/{id}/inspection` | Admin | Record inspection condition and auditable restocking decisions |
| `POST` | `/admin/returns/{id}/refund` | Admin | Initiate the refundable captured amount for an inspected return |
| `GET` | `/admin/notifications/templates` | Admin | List transactional email templates |
| `PUT` | `/admin/notifications/templates/{key}` | Admin | Update an existing template |
| `GET` | `/admin/notifications/delivery-logs?page=1&pageSize=25&status=` | Admin | Read notification job status and delivery attempts |
| `POST` | `/admin/notifications/jobs/{jobId}/retry` | Admin | Reset a failed/pending notification for immediate delivery |
| `GET/POST` | `/admin/promotions` | Admin | List or create coupon promotions |
| `PUT/DELETE` | `/admin/promotions/{id}` | Admin | Update or deactivate a coupon promotion |
| `GET/POST` | `/admin/tax-rules` | Admin | List or configure country/currency tax rules and initial Standard delivery |
| `PUT/DELETE` | `/admin/tax-rules/{id}` | Admin | Update or deactivate a tax and shipping rule |
| `GET/POST` | `/admin/shipping-options` | Admin | List or create destination-specific delivery methods |
| `PUT/DELETE` | `/admin/shipping-options/{id}` | Admin | Update or deactivate a delivery method |
| `GET` | `/products/{productId}/reviews` | Public | Read visible product reviews and rating summary |
| `POST` | `/products/{productId}/reviews` | Customer | Submit a verified-purchase review |
| `PUT/DELETE` | `/products/{productId}/reviews/{reviewId}` | Review owner | Edit or soft-delete the customer's own review |

Authenticated order-list requests always use the account ID from the bearer token;
the optional `customerId` is only used for guest order history. Cancellation is
available before payment capture (`PendingPayment`, `PaymentFailed`) or for
cash-on-delivery orders (`Confirmed`). Captured payments must be refunded
through the payment workflow; fulfillment statuses are constrained to valid
transitions. Shipment allocations are quantity-based and can be split while a
shipment is processing; order shipment history is visible only to the owner or
an Admin. Shipment tracking and label URLs are HTTPS-only. Carrier webhooks
require a provider secret at
`Shipping:Providers:{provider}:WebhookSecret`, an `X-Carrier-Signature` header
containing the hex HMAC-SHA256 of the exact raw request body, and a unique event
ID. Events are deduplicated and transitions are validated. This is a generic
webhook receiver; it does not create carrier accounts, labels, or live carrier
integrations. Configure and test each carrier's payload/signature adapter
before enabling it in production. Guest cart ownership is established by a
30-day, HttpOnly, SameSite=Lax protected cookie. The API ignores client-supplied
guest customer IDs for cart operations and validates the request Origin against
the configured storefront allowlist for anonymous cart mutations. Existing
browser-only guest cart IDs are not accepted as ownership proof.
Wishlist records are owned by the authenticated customer, with a unique
customer/product constraint. Guest wishlists remain in browser storage and are
merged at sign-in; products that are no longer published are reported as
unavailable during the merge. Account wishlist items remain visible if a product
is later unpublished, but cannot be moved to the cart.

Return requests are restricted to delivered orders within the configured window
and to quantities not already requested for return. Admin approval, inspection,
restock decisions, and refund status are recorded in a return timeline. Restock
changes are applied to product/variant stock with a linked stock movement inside
the inspection transaction; the refund is a separate action. Refund amounts are
calculated from returned line-item price, allocated promotion discount, and tax,
excluding shipping, and the payment provider service independently rejects
amounts beyond remaining captured funds. Automatic provider refunds require a
captured online payment; offline/COD reimbursement requires a separate manual
finance process. A return exchange workflow is not enabled.

New reviews are unpublished until an Admin moderates them. Only visible,
non-deleted reviews contribute to public ratings. Submission requires a
delivered purchase and one review per customer/product; the verified-purchase
flag is calculated from order history. Customer edits/deletes are ownership
checked, deletes are soft deletes, and Admin moderation reasons are retained in
review moderation history.

Transactional email jobs and their outbox events are inserted in the same
database save/transaction as supported account, order, payment, shipment,
cancellation, return, and refund changes. Worker delivery uses a two-minute
claim lease and six attempts with bounded exponential retry delay. Delivery
state and SMTP failures are visible to Admins. No marketing/newsletter messages
are sent; customer consent and subscription management are not implemented.

Pricing applies current product/variant markdowns first, then at most one
coupon code to the item subtotal, adds the selected destination-specific
shipping-method fee, and calculates tax on the discounted subtotal plus
shipping. Monetary values use
decimal arithmetic rounded to two places away from zero. Promotions support
percentage or fixed-amount discounts, currency and minimum-subtotal checks,
start/end times, global redemption limits, and per-customer limits. Redemption
counts and order placement are committed in the same serializable SQL
transaction; coupon usage is not restored on cancellation. Configure an active
tax/shipping rule for each destination-country/currency pair before checkout is
available for that destination, and at least one active shipping option must be
configured. Tax rates and fees are business inputs and are
not seeded with assumed jurisdiction values. Each new tax rule creates a
Standard method using the fee and estimate provided when the rule is created;
existing rules are migrated into equivalent Standard methods. Admins can then
configure additional method names, fees, and estimated delivery days. Order records
snapshot subtotal, coupon discount/code, selected shipping method and fee, tax
rate, tax, and total.

Checkout validates the selected saved address (for accounts), cart contents,
current inventory, active coupon, and selected delivery method before showing
the final quote. Order submission repeats all authoritative price and inventory
checks in a serializable database transaction; inventory changes, coupon
redemption, order/line/shipment snapshots, idempotency record, and cart clearing
commit together. Inventory is atomically decremented at order creation and
represented by per-order-line reservations plus stock movements. Verified
payment commits online reservations; reservation expiry marks unpaid orders
failed and releases stock; eligible order cancellation releases reserved stock
only once. COD reservations are committed when the order is accepted.

`POST /orders` requires an `Idempotency-Key` request header (16–100
ASCII letters, digits, hyphens, or underscores), a selected `shippingOptionId`,
and `termsAccepted: true`; the order records when consent was accepted. The key
is scoped to the checkout customer and
persisted with a SHA-256 fingerprint of the checkout request. Repeating the
same request with the same key returns the original order without consuming
stock or a coupon again; reusing a key with different checkout details returns
HTTP 409. The storefront keeps the key and a non-reversible request fingerprint
in session storage so a retry after a network timeout replays the same attempt.

Checkout accepts `paymentMethod: "online"` or `"CashOnDelivery"`. Online orders
are created as `PendingPayment`; cash-on-delivery orders are `Confirmed` with
payment due on delivery. Only a verified Razorpay callback or webhook can move
an online order to `Paid`. The Razorpay adapter creates hosted Payment Links,
persists provider references and transaction history, deduplicates signed
webhook event IDs, supports full/partial refunds, and exposes an Admin
reconciliation operation. Refund outcomes that cannot be confirmed are held
for review rather than silently retried.

Configure `Payments:Razorpay:KeyId`, `Payments:Razorpay:KeySecret`, and
`Payments:Razorpay:WebhookSecret` in the deployment secret store; never commit
these credentials. Also set `Frontend:BaseUrl` to the HTTPS storefront origin
and configure the Razorpay webhook URL as
`https://<api-host>/api/v1/payments/webhooks/razorpay` with the same webhook
secret. Until these settings and a live merchant account are configured, the
API rejects online checkout instead of simulating success. Provider tests,
merchant onboarding, settlement configuration, and operational reconciliation
must be completed before accepting production traffic. Amount conversion
currently supports currencies with exactly two minor-unit decimal places; the
store does not convert currencies. Catalog and sample prices currently use
USD, so confirm Razorpay account/currency support and review prices before
launch.

The storefront redirects customers to Razorpay hosted checkout and verifies
the callback with the API before showing paid status. It also supports
cash-on-delivery, a customer account page for profile updates and
order/wishlist/bag shortcuts, and a support page with checkout and order FAQs.
Payment initiation and order status remain separate: a provider redirect alone
never marks the order paid.

Order history includes the creation timestamp and item/address snapshots. The
storefront displays all orders for the current account or browser guest ID,
supports expandable order details, and allows signed-in customers to cancel
eligible orders. Audit logs are append-only application records for account
registration/sign-in/profile/logout, order creation/cancellation, and Admin
catalog/category/inventory/order-status changes. Audit records include actor,
action, entity, timestamp, and request IP where available; credentials,
bearer-token values, and payment credentials are never written. The audit
endpoint is Admin-only and accepts page sizes from 1 to 100.

Signed-in Customers can manage up to 10 saved delivery addresses, choose a
default (the first saved address becomes the default, and an address book with
saved entries always retains a default), and select an address during checkout.
Addresses store ISO-shaped
country and currency-preference codes. The preference is informational only:
the order total and product prices remain in the catalog currency; no exchange
rate conversion or currency relabeling occurs. Authenticated checkout must use
an address owned by that customer. Guest checkout remains available with a
one-time shipping address.

Products include Admin-managed seller name/contact email and estimated delivery
days (1–90). Orders snapshot seller details, destination country and currency
preference, delivery recipient/phone, and an initial delivery estimate calculated
from the longest product lead time. Admins can update order status and add
customer-facing shipment events, carrier, tracking number, HTTPS tracking URL,
or a revised delivery estimate separately for each seller shipment via
`PATCH /api/v1/admin/orders/{id}/shipments/{shipmentId}`. Items from the same
seller in an order are grouped into one shipment. Admins can split a processing
shipment by item quantity, and customer shipment history reflects each
allocation. Customer order details display each seller's item allocation,
delivery estimate, tracking details, and status history. Carrier data and
delivery dates can be maintained manually or updated through the generic
signature-verified carrier webhook. There is no provider-specific carrier
account, label-generation, or tracking API integration. Existing orders receive
shipment records backfilled from the previous order-level tracking fields by the
`AddSellerShipments` migration; `AddInventoryAndFulfillment` backfills each
shipment allocation to the historical order-line quantity.

The Admin dashboard summarizes registered customers, active products, orders,
net captured USD payments, seven-day gross captured USD payments, order statuses,
low-stock products, and recent reviews. The net-captured metric subtracts recorded
refunds and excludes cash-on-delivery and disputed payments; the seven-day trend
groups successful USD captures by UTC capture date before refunds. Other
currencies are not converted in the dashboard. Reviews are stored in SQL Server and can be submitted only by a signed-in
Customer with a delivered order containing the product. Each customer may submit
one review per product. Public review listings include only visible reviews;
Admins can hide or republish reviews, and the public average/count reflect only
visible reviews. The review table and its constraints are created by the
`AddProductReviews` migration.

Customer catalog filters are applied by the API before pagination. Price ranges
use the discounted effective price; minimum rating uses the average of visible
reviews; brand, minimum discount, category, and in-stock filters are also
available. Product brand is managed with the Admin product form and stored by
the `AddProductBrand` migration. The search response includes visible-review
rating averages and counts for each product card.

## Admin reporting, content management, and support

Admin reports are available at `/api/v1/admin/reports?from=YYYY-MM-DD&to=YYYY-MM-DD`.
Dates are interpreted as inclusive UTC calendar dates; the maximum range is 366
days. Financial rows are grouped by currency (no exchange rates are applied).
Gross sales use the immutable original order-line unit prices. Discounts include
line-level product markdowns and allocated promotion discounts. Net merchandise
sales are gross merchandise sales minus those discounts, excluding tax and
shipping.
Processed refunds are reported separately by refund currency and creation date.
Orders marked Cancelled, Refunded, PaymentFailed, or PendingPayment are excluded
from sales totals; confirmed cash-on-delivery orders are included as booked
merchandise sales, not collected cash. The report also includes order status distribution, top products,
category totals, failed payments, and overdue seller-shipment delivery estimates
(falling back to the order estimate for older orders without shipment records).
`/api/v1/admin/reports/export?type=orders|products|categories&from=...&to=...`
returns CSV. Synchronous exports are capped at 10,000 rows; narrow the date range
for larger datasets. Background report exports are not yet implemented.

Content pages are managed at `/api/v1/admin/content/pages` and publicly served
only after publication at `/api/v1/content/pages`. Drafts, future scheduled
publication, preview, per-change history, and rollback are supported. A hosted
worker publishes scheduled pages within approximately 30 seconds. Page text is
stored and rendered as plain text (not HTML), preventing script markup from
being executed. Image blocks currently accept HTTPS URLs; CMS image uploads,
rich-text HTML, and managed media storage are not implemented. Product images
remain governed by the separate object-storage deployment limitation above.

Customer support tickets are scoped to the authenticated customer and may
optionally reference only that customer's own order. Staff endpoints under
`/api/v1/admin/support` allow Admin and Support roles to search tickets and
orders, inspect payment/shipment status context, assign tickets to Admin or
Support users, update status/priority, escalate, add internal notes, and send
customer-visible replies. Customers never receive internal notes. Staff
interventions are recorded in the audit log. Support accounts must be assigned
the `Support` role by an authorized account-management process; there is no
support-user provisioning screen or automated SLA/escalation policy.

`CommerceModules16To18.http` contains example requests for these endpoints.

## Audit, security monitoring, and background processing

Administrative and sensitive workflows write to `AuditLogs`; each record
includes its actor, action, target, timestamp, IP address when available, and
the request correlation ID. The API assigns or validates `X-Correlation-ID`
and returns it on the response, so it can be used to correlate client reports,
audit entries, and service logs. Audit search is Admin-only and supports action,
entity type, actor email, entity ID, and bounded UTC date filters.
`/api/v1/admin/audit-logs/export` and
`/api/v1/admin/security-events/export` produce CSV with formula-injection-safe
cells and a 10,000-row cap.

Failed login attempts and rate-limited requests create `SecurityEvents` with a
fixed, non-sensitive explanation, actor ID when authenticated, IP address, and
correlation ID. Credentials, submitted login emails, tokens, request bodies,
and payment secrets are not written to these events. Security-event search and
export are Admin-only. Audit and security records are retained indefinitely by
the application by default; no automatic deletion job is enabled. Before
production, the operator must approve and implement a retention/archive policy
appropriate to legal, regulatory, and incident-response requirements. Access
to the database and exports should be limited and exports handled as sensitive
operational data.

The notification outbox uses durable notification jobs with a bounded retry
policy and delivery logs. Stock reservations are expired by a hosted worker;
scheduled content pages are published by a hosted worker. Payment
reconciliation can run from the existing Admin endpoint and is also scheduled
by a hosted worker. The scheduled runner uses a SQL-backed lease, so only one
API instance reconciles at a time; failed or interrupted runs are visible in
the reconciliation history. `/api/v1/admin/background-jobs/status` reports
notification, outbox, and latest reconciliation state. Scheduled reconciliation
is disabled in Development; production startup requires
`BackgroundJobs__PaymentReconciliation__Enabled=true`, a valid interval from 5
to 1,440 minutes, and Razorpay credentials. It waits one interval after startup
before the first scheduled run.

`CommerceModules19To20.http` contains example audit, security, and background
operations requests. Provider-specific shipping synchronization, durable
catalog-import jobs, and asynchronous large-report exports are not implemented:
shipping status continues to use the signed carrier webhook/manual fulfillment
workflow, and report CSV exports remain synchronous and capped as described
above. Notification templates and sender/provider configuration still require
real deployment credentials. The deployment baseline is not a certification
that external integrations, restore drills, retention approvals, or production
monitoring have been completed.

## Azure/container deployment baseline

The API and SPA have production container builds. Build images from the
repository root:

```powershell
docker build -f backend/Dockerfile -t <registry>.azurecr.io/marketmate-api:<tag> backend
docker build -f frontend/Dockerfile --build-arg VITE_API_BASE_URL=https://<api-host> -t <registry>.azurecr.io/marketmate-web:<tag> frontend
```

Deploy the images to separate Azure Container Apps (API ingress on port 8080;
frontend ingress on port 8080). Configure an Azure SQL database with TLS and
network access restricted to the app environment. Put the database connection
string in Azure Key Vault and reference it as the Container App secret
`ConnectionStrings__CommerceDb`. Set `Cors__AllowedOrigins` to the exact HTTPS
frontend origin with the indexed key `Cors__AllowedOrigins__0` and configure `/health/live` as the liveness probe and
`/health/ready` as the API readiness probe. Configure
`Payments__Razorpay__KeyId`, `Payments__Razorpay__KeySecret`, and
`Payments__Razorpay__WebhookSecret` as Container App secrets. Enable scheduled
reconciliation with `BackgroundJobs__PaymentReconciliation__Enabled=true` and
set `BackgroundJobs__PaymentReconciliation__IntervalMinutes` to an approved
value from 5 to 1,440. Set
`Frontend__BaseUrl` to the HTTPS storefront URL. Do not expose Swagger or the
SQL server publicly.

Apply reviewed, idempotent migration SQL as a release step from a trusted
deployment runner, before directing traffic to code that requires the new
schema:

```powershell
New-Item -ItemType Directory -Force artifacts | Out-Null
dotnet tool run dotnet-ef migrations script --idempotent --project src/Shop.Infrastructure --startup-project src/Shop.WebApi --configuration Release --output artifacts/CommerceDb.sql
```

Configure log collection, alerts, backups/restore testing, scaling, DNS, TLS,
and secret rotation in Azure before go-live. The container setup is a deployable
baseline, not an executed Azure deployment: this project does not include a
provisioned subscription, Azure resource templates, CI/CD credentials, or a
verified live Razorpay merchant environment. The browser token is currently held in
`localStorage`; production use still requires a security review and a session
design that protects tokens from script access.
