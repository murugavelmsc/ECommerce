# E-Commerce Platform — End-to-End Project Blueprint

**Stack:** React + TypeScript · ASP.NET Core Web API (.NET) · Clean Architecture · SOLID · SQL Server  
**SQL Server instance requested:** `MURUGAVEL-SADAG`  
**Database name used in examples:** `CommerceDb`  
**Document purpose:** Detailed architecture, requirements, folder structure, database design, API contracts, implementation sequence, testing, and deployment guide.

> This is a project blueprint and implementation guide, not a claim that a production store has already been implemented. Adapt payment, tax, privacy, shipping, and deployment choices to the business and region.

---

## 1. Project goals

Build a maintainable, secure, testable e-commerce application with:

- Customer-facing storefront and responsive product browsing.
- Registration, login, account profile, and address book.
- Product categories, variants, images, search, filtering, sorting, and pagination.
- Persistent cart, wishlist, promotions, and server-side price calculation.
- Checkout, payment-provider integration, order confirmation, and order history.
- Inventory management, stock reservations, shipments, cancellations, returns, and refunds.
- Admin portal for catalog, orders, inventory, promotions, users/roles, and reports.
- Clean separation of business rules, use cases, persistence, and presentation.
- SQL Server persistence using Entity Framework Core and migrations.
- Automated tests, structured logs, health checks, and repeatable deployment.

### 1.1 Recommended delivery strategy

Start as a **modular monolith**: one API deployment, one relational database, and clearly separated modules. This is simpler to develop and operate than microservices while retaining boundaries that can support later extraction if real scaling or team ownership needs justify it.

### 1.2 MVP scope

Deliver these first:

1. Catalog and product details.
2. Customer identity and authorization.
3. Cart and price revalidation.
4. Checkout with one payment provider in sandbox mode.
5. Orders and order history.
6. Basic admin catalog and order management.
7. SQL migrations, tests, logging, deployment pipeline, backups.

Add recommendations, advanced promotion combinations, multi-warehouse inventory, loyalty programs, and service decomposition after the core purchase flow is reliable.

### 1.3 Detailed functional specifications

These requirements describe expected behavior and acceptance criteria; they do
not imply that the current application already implements every capability.
Business policies marked **Decision required** must be approved before the
related production feature is enabled. The API is authoritative for identity,
prices, eligibility, inventory, payment state, order state, and permissions.

#### Customer accounts

- **Registration:** Normalize email for uniqueness; validate email, password
  policy, and names on the server. Create an unverified account, send a
  single-use expiring verification link, and rate-limit registration and
  resend attempts. Public responses must not disclose whether an email exists.
- **Verification and sessions:** Verification tokens are random, single-use,
  expiring, and invalidated when superseded. Define session/token lifetime,
  refresh/rotation, idle expiry, concurrent-session policy, and revocation.
  Logout revokes the active session; password reset, account closure, and
  suspected compromise revoke all sessions. Expired/revoked sessions return
  `401` and require reauthentication.
- **Login and reset:** Use generic login/reset responses, rate limits, secure
  password hashing, and short-lived single-use reset tokens. Never email,
  log, or persist a plaintext password. Reset completion revokes old sessions.
- **Profile, addresses, closure:** A customer can read/update only their own
  profile and manage multiple labeled delivery addresses with recipient,
  contact, country, and postal details. Validate fields server-side and
  enforce a single default address. Checkout copies the selected address into
  an immutable order snapshot; later edits/deletion do not change placed
  orders. Account closure requires recent reauthentication and confirmation,
  revokes sessions, stops marketing, and applies documented retention,
  deletion/pseudonymization, and recovery-window rules. **Decision required:**
  verification policy, session strategy/lifetime, address limits, and legal
  retention period.

#### Catalog

- **Products/categories:** Admins create, edit, archive, and publish products
  and categories. Public search/detail endpoints return only published,
  active records. Publishing requires configured mandatory fields (including
  SKU, category, price/currency, description, and image/alt text); unpublishing
  never deletes existing order snapshots. SKU and slug uniqueness are enforced
  by the database.
- **Variants/attributes:** Support typed product attributes and purchasable
  variants (such as size/color), unique variant SKUs, valid option
  combinations, active state, and variant-specific price/stock as configured.
  Cart and order lines reference the selected variant and snapshot its SKU and
  display label.
- **Images/lifecycle:** Store image bytes in object/media storage and metadata
  (key, URL, alt text, order) in SQL. Validate authorization, decoded content,
  file type, and size; do not trust filenames or extensions. Define Draft,
  Scheduled (optional), Published, and Archived behavior, including cached
  visibility.
- **Search/SEO:** Search, category/brand/attribute/price/availability filters,
  allowlisted sorting, deterministic tie-breaks, bounded pagination, and
  documented empty results. Apply filters before pagination. Published
  products/categories have canonical URLs and unique SEO title/description;
  slug changes define redirects, and private/archived content is not exposed
  in search, sitemap, structured data, or cached pages.

#### Cart and wishlist

- Guests may add, inspect, update, and remove cart lines without an account.
  Signed-in cart ownership is resolved from the authenticated principal, not a
  submitted customer ID. On sign-in, merge carts using an explicit duplicate
  and quantity policy; return item-level conflicts for unavailable or
  over-limit items.
- Quantity is a positive integer within configured per-line/order bounds.
  Revalidate publication, variant, availability, and price on every mutation
  and before checkout. Do not silently remove or substitute unavailable items.
- Cart prices are estimates only. Reprice on the server; if price, discount,
  currency, or availability changed, show the affected lines and require
  customer review before submission. Never add unlike currencies.
- Wishlists support add/remove/clear and deduplicate entries. Define guest
  persistence and merge behavior. An archived/unavailable saved item remains
  identifiable but cannot be purchased until eligible.

#### Pricing and promotions

- The server generates an expiring, versioned quote containing line prices,
  discounts, tax, shipping, currency, total, and customer actions. Ignore
  client-submitted totals. Persist the quote/calculation snapshot used by the
  resulting order.
- Use decimal arithmetic and document currency precision, rounding mode and
  stage. Currency preference is not transaction currency. **Decision required:**
  supported currencies, FX source/timestamp, conversion and fee policy, and
  manual price-change approval. Never relabel an amount without converting it.
- Define price-rule precedence (sale, customer group, quantity break, timed
  offer), eligibility, timezone boundaries, and start/end behavior.
- Coupon checks include active/date window, minimum spend, eligible products/
  categories/customer, currency, per-customer and global limits. Return
  actionable reason codes without leaking personal data. Explicitly define
  stacking and exclusions.
- Enforce redemption limits transactionally under concurrency with a unique
  order/customer redemption record. Reserve redemption capacity during
  checkout and release it on failed/expired checkout. Simultaneous requests
  cannot exceed configured caps.

#### Checkout

- Collect and validate destination, address, shipping service, contact, and
  required consent. Show available delivery options only for serviceable
  destinations; each option has server-owned price, service level, and clearly
  labeled estimate. Address syntax validation must not claim deliverability.
- Calculate tax from configured jurisdiction, destination, product tax
  classification, and customer status. Persist jurisdiction, rate, taxable
  base, and amount. **Decision required:** tax rules/provider and tax-inclusive
  or exclusive pricing.
- Before confirmation, display immutable item/variant prices, discounts,
  coupon, tax, shipping, total, currency, destination, delivery estimate, and
  payment option. Expired or changed quotes are recalculated and require fresh
  confirmation.
- Require a high-entropy idempotency key scoped to customer or guest checkout.
  A repeat with the same key and payload returns the original result; same key
  with different payload returns conflict. A timeout cannot create a second
  order or charge.
- In one transaction persist order/address/line snapshots and stock/promotion
  reservations before initiating payment. Initiation failure transitions to a
  defined retry/failure state and releases reservations under policy; browser
  redirects are never proof of payment.

#### Payments

- Create provider sessions server-side for the exact approved amount/currency.
  Use provider-hosted/tokenized card entry; never receive/store raw card number
  or CVV. Separate sandbox/production settings and secrets.
- Persist provider/reference, order, amount, currency, and payment lifecycle.
  Define legal transitions for pending, authorized, captured, failed,
  cancelled, partially refunded, refunded, and disputed states.
- Verify webhook signature, timestamp/replay window, provider account,
  reference, amount, and currency before mutation. Persist provider event ID
  with a unique constraint; process duplicate events idempotently. Unknown or
  mismatched events are quarantined/alerted, not heuristically attached.
- Distinguish decline, abandonment, outage, timeout, and unknown outcome.
  Retries cannot double-capture. Reconcile pending/unknown transactions with
  provider statements and alert on mismatches.
- Refunds have durable amount, reason, actor, provider reference, and status.
  Enforce cumulative refunds no greater than captured amount under concurrency;
  handle partial refunds and disputes. Mark complete only after provider
  confirmation. **Decision required:** provider, capture/settlement, refunds,
  disputes, and reconciliation policies.

#### Inventory

- Maintain an auditable stock ledger for receipts, adjustments, reservations,
  releases, shipment, and returns, with quantity delta, reason, reference,
  actor/source, and UTC timestamp. Current stock must reconcile to the ledger.
- Reserve atomically during checkout with order reference and expiry; confirm
  on successful payment and release on failure, cancellation, or expiry. An
  idempotent worker handles expired reservations.
- Prevent overselling through transactions and concurrency control (row
  version or conditional updates). Conflicts return affected SKUs and
  available quantities so the customer can review.
- Admin adjustments require reason and audit. Configure per-SKU/warehouse
  low-stock thresholds and deduplicate alerts until stock changes.
  **Decision required:** global versus multi-warehouse stock, allocation,
  backorder, and reservation expiry rules.

#### Orders

- Snapshot product/variant SKU and name, seller, quantity, price, currency,
  discount, tax, shipping allocation, and destination address. Catalog or
  profile edits never rewrite order history, receipts, or invoices.
- Implement an explicit server-side state machine with allowed transitions,
  from/to status, actor/source, reason, timestamp, and correlation ID.
  Reject invalid or stale transitions with conflict; do not accept arbitrary
  status strings.
- Define cancellation eligibility by payment and fulfillment state. Atomically
  stop eligible unshipped work and release reservations; captured funds create
  refund work, not a false "refunded" success state.
- Customers can view only their orders; Admin access is authorized and
  audited. Provide durable status timelines and reproducible invoices/receipts
  containing regionally required seller, tax, currency, address, and payment
  facts. **Decision required:** cancellation and invoice/legal requirements.

#### Fulfillment

- Picking/packing records location, operator, and picked/packed quantities;
  quantities cannot exceed unfulfilled order quantities. Operations are
  auditable and safely retryable.
- Support multiple shipments per order, including multiple parcels from one
  seller. Each shipment lists order-line quantities; total shipped quantity
  cannot exceed ordered quantity. A line can split across parcels only if
  policy permits. Seller shipments are not assumed to be one parcel each.
- Track shipment state (Created, Picking, Packed, Shipped, InTransit,
  OutForDelivery, Delivered, Exception, Cancelled) with validated transitions
  and timestamped events. Derive/maintain order-level status consistently when
  shipments are only partially complete.
- Persist carrier, tracking reference/HTTPS URL, event source, and
  shipment-specific estimate. Mark manual estimates as estimates and show
  last-updated time. Carrier integration failures are visible, boundedly
  retried, and do not fabricate successful delivery.
- Deduplicate carrier events; handle out-of-order events without regressing
  terminal states absent an audited correction. Define proof-of-delivery and
  delivery dispute process. **Decision required:** carrier, warehouse, parcel
  splitting, and delivery confirmation policies.

#### Returns

- Show applicable return window/exclusions. Customers can request return for
  eligible delivered lines and quantities; requested plus previously returned
  quantity cannot exceed delivered quantity. Capture reason and return method.
- Apply explicit automatic/manual approval rules; create unique authorization
  and instructions. Admin decisions are audited and customer-visible.
- Record received quantities, condition, inspection, and restock/dispose/repair
  decision. Add stock only after explicit restock decision via a linked ledger
  movement.
- Support partial refunds/exchanges with inventory/payment checks and provider
  idempotency. Show return shipment, inspection, and refund state in order
  history. **Decision required:** return window, exclusions, shipping
  responsibility, fees, and refund timelines.

#### Administration

- Enforce server-side least-privilege permissions for catalog, prices,
  customer data, inventory, fulfillment, refunds, moderation, and reports.
  Sensitive actions can require stronger authentication. UI visibility is not
  authorization.
- Bulk imports/exports provide preview, dry-run, row-level errors, and defined
  transactional/resumable commit behavior. Imports cannot bypass SKU,
  publication, price, or inventory rules.
- Admin order search is bounded/paginated and filters by order, customer,
  state, seller, shipment, and date. Material changes include a reason.
- Moderate/report/restore reviews and suspend accounts under explicit policy.
  Admins cannot grant privileges above their own authority.
- Append-only audit records include actor/role, action, entity, time,
  trace/correlation ID, outcome, and reason. Exclude credentials, tokens,
  payment secrets, and unnecessary full-address/PII content.

#### Customer engagement

- Reviews follow verified-purchase rules, rating bounds, one-review/update
  policy, moderation, and abuse controls. Hidden reviews do not affect public
  counts or averages.
- Recommendations respect consent, product publication/availability, and
  privacy; never expose another customer's activity.
- Newsletter opt-in is explicit and purpose-specific; persist timestamp,
  source, and policy version. Unsubscribe propagates to queued campaigns.
  Transactional order messages are separate from marketing consent.

#### Reporting

- Provide sales, tax, discounts, refunds, inventory, and customer-activity
  reports with named timezone/date boundaries, currency, and metric definitions.
  Reconcile to orders/payments/refunds and state treatment of cancellations,
  partial refunds, and split shipments.
- Restrict customer-level reports/exports by role; minimize PII and audit
  access/download. Large exports run asynchronously and expire from protected
  storage. A fixed data snapshot and parameter set must yield reproducible
  output.

#### Notifications

- Define localized, versioned templates/triggers for verification, reset,
  order/payment changes, shipment/delivery, cancellation, returns, and refunds.
  Render from persisted snapshots, not mutable catalog values.
- Commit notification intent with business changes through a durable outbox.
  Deliver asynchronously with bounded exponential retries, deduplication key,
  attempt history, dead-letter queue, and operator replay. Email failure does
  not roll back a placed order.
- Track provider message ID and queued/sent/delivered/bounced/failed status
  where supported. Redact sensitive content in logs; respect marketing
  suppression and consent.

#### Platform operations

- CI validates build/tests, dependency and secret scans, and creates immutable
  artifacts. Promote through isolated environments with approvals; keep secrets
  out of source, logs, and artifacts.
- Validate required configuration at startup and fail clearly for invalid
  production settings. Separate environment credentials/data; restrict CORS,
  hosts, network, and database privileges.
- Generate reviewed migration scripts, back up before destructive changes,
  prefer expand/migrate/contract, and migrate as a controlled release step.
  Document forward-fix and rollback; do not assume database rollback is safe.
- Emit structured logs, metrics, and traces with correlation IDs and
  redaction. Alert on payment/webhook failures, stuck orders, reservation
  expiry, outbox backlog, database health, and error rates. Test security,
  authorization, abuse, and load before release.
- Define recovery point/objectives and retention. Encrypt and restrict
  backups; perform documented restore drills and verify application/schema
  compatibility after restore.

#### Decisions required before production

Approve supported regions/currencies and FX/rounding; tax rules; shipping
zones/rates and promised delivery semantics; payment provider/capture/
settlement; reservation expiry/backorders; cancellation, returns, refunds,
and disputes; account verification/session/retention; notification providers
and consent; warehouse/parcel-splitting policy; and operational recovery
objectives. Until configured and tested, keep affected behavior disabled or
clearly manual/non-production—never represent a simulation as a production
integration.

---

## 2. Technology choices

| Area | Recommended option | Responsibility |
|---|---|---|
| Frontend | React + TypeScript + Vite | Storefront and admin UI |
| Routing | React Router | URL routing, nested routes, route-level loading |
| Server state | TanStack Query | API cache, query invalidation, loading/error states |
| Forms | React Hook Form + Zod | Form state and client-side schema validation |
| HTTP | Fetch wrapper or Axios | Base URL, request IDs, normalized API errors |
| UI | Accessible component system + CSS/Tailwind if desired | Consistent reusable UI |
| Backend | ASP.NET Core Web API | HTTP endpoints, auth, API versioning |
| Application | C# use cases / handlers | Commands, queries, orchestration |
| Domain | C# domain model | Entities, value objects, invariants, domain events |
| Persistence | EF Core + SQL Server provider | ORM, transactions, migrations |
| Validation | FluentValidation or equivalent | Application request validation |
| API documentation | OpenAPI / Swagger | Interactive API contract |
| Logging | `ILogger` with structured logging provider | Diagnostics and correlation |
| Backend tests | xUnit + integration test host | Unit and API tests |
| Frontend tests | Vitest + React Testing Library | Component and hook tests |
| Browser tests | Playwright | Full user journeys |
| Deployment | Docker or platform-native deployment + CI/CD | Repeatable build and release |
| Optional cache | Redis | Shared cache/rate-limit state where justified |
| Optional jobs | Hosted worker / job scheduler | Email, outbox processing, reconciliation |

Pin supported package versions together and update them intentionally. Do not blindly copy old package versions from examples.

---

## 3. High-level architecture

```text
Customer / Administrator
          |
          v
React + TypeScript
  Pages, feature modules, UI state
          |
          | HTTPS + JSON
          v
ASP.NET Core Web API
  Authentication, authorization, HTTP contracts
          |
          v
Application layer
  Commands, queries, validators, use cases, ports
          |
          v
Domain layer
  Entities, value objects, business rules, domain events
          ^
          | implements application-defined interfaces
Infrastructure layer
  EF Core, SQL Server, payment/email adapters, storage
          |
          v
SQL Server: MURUGAVEL-SADAG
  CommerceDb
```

Cross-cutting concerns: validation, structured logging, correlation IDs, rate limiting, health checks, caching, audit events, and exception handling.

### 3.1 Dependency direction

- `Shop.Domain` references no application framework, HTTP, EF Core, or frontend code.
- `Shop.Application` references `Shop.Domain` and defines interfaces it needs.
- `Shop.Infrastructure` references Application and Domain and implements persistence/external integrations.
- `Shop.WebApi` references Application and Infrastructure for composition and HTTP hosting.
- React communicates with the API through explicit request/response contracts.
- Controllers/endpoints must not contain business workflows or access `DbContext` directly.

### 3.2 Suggested solution layout

```text
ecommerce-platform/
├── frontend/
│   ├── public/
│   ├── src/
│   ├── tests/
│   ├── package.json
│   └── vite.config.ts
├── backend/
│   ├── Shop.sln
│   ├── src/
│   │   ├── Shop.Domain/
│   │   ├── Shop.Application/
│   │   ├── Shop.Infrastructure/
│   │   ├── Shop.WebApi/
│   │   └── Shop.Worker/                 # optional
│   └── tests/
│       ├── Shop.Domain.Tests/
│       ├── Shop.Application.Tests/
│       ├── Shop.Infrastructure.Tests/
│       ├── Shop.Api.IntegrationTests/
│       └── Shop.Architecture.Tests/
├── database/
│   ├── scripts/
│   ├── seed/
│   └── diagrams/
├── docs/
│   ├── architecture.md
│   ├── api.md
│   ├── decisions/
│   └── runbooks/
├── deploy/
│   ├── docker/
│   └── ci/
├── .editorconfig
├── .gitignore
└── README.md
```

---

## 4. Frontend architecture (React)

Use feature-based organization. A feature owns its pages, API functions, hooks, schemas, types, and feature-specific components. Keep generic design-system components in a shared folder.

```text
frontend/
├── public/
├── src/
│   ├── app/
│   │   ├── router/
│   │   │   ├── routes.tsx
│   │   │   └── RequireAuth.tsx
│   │   ├── providers/
│   │   │   ├── QueryProvider.tsx
│   │   │   └── AppProviders.tsx
│   │   └── App.tsx
│   ├── assets/
│   ├── components/
│   │   ├── ui/                 # Button, Input, Modal, Badge
│   │   └── layout/             # Header, Footer, Breadcrumbs
│   ├── features/
│   │   ├── catalog/
│   │   │   ├── api/catalog.api.ts
│   │   │   ├── components/
│   │   │   ├── hooks/useProducts.ts
│   │   │   ├── schemas/
│   │   │   ├── types/
│   │   │   └── pages/
│   │   ├── auth/
│   │   ├── cart/
│   │   ├── checkout/
│   │   ├── orders/
│   │   ├── account/
│   │   ├── wishlist/
│   │   ├── reviews/
│   │   └── admin/
│   ├── lib/
│   │   ├── apiClient.ts
│   │   └── errors.ts
│   ├── hooks/
│   ├── styles/
│   ├── test/
│   └── main.tsx
├── .env.example
└── package.json
```

### 4.1 State management rules

- **Server state:** TanStack Query (products, order history, profile, admin lists).
- **Local UI state:** React state for menus, tabs, dialog visibility, and temporary selections.
- **Cart state:** API-backed cart for signed-in customers; guest cart may be stored locally, then merged safely after login.
- **Form state:** React Hook Form with Zod schemas.
- Avoid duplicating API data in a global store unless there is a clear reason.
- Invalidate/refetch relevant queries after mutations; do not silently leave stale prices or stock statuses.

### 4.2 Frontend conventions

- TypeScript strict mode enabled.
- Avoid `any`; define request/response types.
- API base URL comes from environment configuration, not hard-coded source.
- Centralize API error normalization and correlation/request IDs.
- Build shared UI components with keyboard access, visible focus, labels, and predictable variants.
- Provide loading, empty, error, success, and disabled states for data-driven screens.
- Lazy-load large routes such as the admin area.
- Use semantic HTML and accessible names for controls.
- Client validation improves UX; the server remains authoritative.

### 4.3 Example API client

```ts
// src/lib/apiClient.ts
const baseUrl = import.meta.env.VITE_API_BASE_URL;

export class ApiError extends Error {
  constructor(
    message: string,
    public readonly status: number,
    public readonly code?: string,
    public readonly traceId?: string,
  ) {
    super(message);
  }
}

export async function apiRequest<T>(
  path: string,
  init: RequestInit = {},
): Promise<T> {
  if (!baseUrl) throw new Error("VITE_API_BASE_URL is not configured");

  const response = await fetch(new URL(path, baseUrl), {
    ...init,
    credentials: "include", // if using cookie-based authentication
    headers: {
      Accept: "application/json",
      ...(init.body ? { "Content-Type": "application/json" } : {}),
      ...init.headers,
    },
  });

  if (!response.ok) {
    const problem = await response.json().catch(() => null);
    throw new ApiError(
      problem?.title ?? "The request could not be completed.",
      response.status,
      problem?.code,
      problem?.traceId,
    );
  }

  if (response.status === 204) return undefined as T;
  return (await response.json()) as T;
}
```

For cookie authentication, implement an appropriate CSRF protection strategy for state-changing requests. Adapt response parsing if the API returns non-JSON content.

### 4.4 Example catalog query

```ts
// src/features/catalog/hooks/useProducts.ts
import { useQuery } from "@tanstack/react-query";
import { apiRequest } from "@/lib/apiClient";

export type ProductSummary = {
  id: string;
  name: string;
  slug: string;
  price: number;
  currency: string;
  imageUrl?: string;
  stockStatus: "in-stock" | "out-of-stock";
};

type ProductPage = {
  items: ProductSummary[];
  page: number;
  pageSize: number;
  totalCount: number;
};

export function useProducts(search: string, page: number) {
  return useQuery({
    queryKey: ["products", { search, page }],
    queryFn: () =>
      apiRequest<ProductPage>(
        `/api/v1/products?search=${encodeURIComponent(search)}&page=${page}`,
      ),
  });
}
```

Keep query keys stable and include every filter that changes the result.

---

## 5. Backend architecture (ASP.NET Core Clean Architecture)

```text
backend/src/
├── Shop.Domain/
│   ├── Common/
│   ├── Entities/
│   ├── ValueObjects/
│   ├── Enums/
│   ├── Events/
│   ├── Exceptions/
│   └── Rules/
├── Shop.Application/
│   ├── Abstractions/
│   ├── Common/
│   ├── Features/
│   │   ├── Products/
│   │   │   ├── Commands/
│   │   │   ├── Queries/
│   │   │   ├── DTOs/
│   │   │   └── Validators/
│   │   ├── Categories/
│   │   ├── Cart/
│   │   ├── Checkout/
│   │   ├── Orders/
│   │   ├── Payments/
│   │   ├── Inventory/
│   │   ├── Customers/
│   │   └── Admin/
│   ├── Behaviors/
│   ├── Mapping/
│   └── DependencyInjection.cs
├── Shop.Infrastructure/
│   ├── Persistence/
│   │   ├── CommerceDbContext.cs
│   │   ├── Configurations/
│   │   ├── Interceptors/
│   │   └── Migrations/
│   ├── Repositories/
│   ├── Identity/
│   ├── Payments/
│   ├── Shipping/
│   ├── Email/
│   ├── Storage/
│   └── DependencyInjection.cs
├── Shop.WebApi/
│   ├── Controllers/             # or endpoint groups
│   ├── Contracts/
│   ├── Middleware/
│   ├── Authorization/
│   ├── Filters/
│   └── Program.cs
└── Shop.Worker/                 # optional outbox/background processing
```

### 5.1 Domain layer

Responsibilities:
- Entities and value objects.
- Business invariants and state transitions.
- Domain events.
- Domain-specific exceptions/rules.

Examples: `Product`, `Order`, `OrderItem`, `Money`, `Address`, `SKU`, `InventoryItem`.

Avoid putting HTTP request models, EF configuration, payment SDK objects, or database connection strings in Domain.

### 5.2 Application layer

Responsibilities:
- Use cases such as `CreateProduct`, `SearchProducts`, `AddCartItem`, `PlaceOrder`, `CancelOrder`.
- Input/output DTOs.
- Validation and authorization requirements at use-case boundaries.
- Interfaces for persistence and external services.
- Transaction coordination and mapping.
- Application-level errors/results.

Use one clear use case per command/query. A mediator is optional; it should not obscure straightforward code.

### 5.3 Infrastructure layer

Responsibilities:
- `DbContext`, EF entity configurations, migrations.
- Repository implementations where useful.
- Identity store and password-reset delivery.
- Payment/shipping/email/storage adapters.
- Outbox dispatcher and integration with external systems.
- Database-specific queries and performance optimizations.

### 5.4 Web API layer

Responsibilities:
- HTTP routes and status codes.
- Request binding and API contract validation.
- Authentication and authorization configuration.
- OpenAPI setup, CORS, rate limiting, exception handling, health endpoints.
- Mapping application results to HTTP responses.

Do not expose EF entities directly as public API response models.

---

## 6. SOLID principles in this project

| Principle | Practical application | Avoid |
|---|---|---|
| **S — Single Responsibility** | Controllers handle HTTP; use cases orchestrate a single workflow; repositories persist; validators validate. | One giant `CommerceService` containing all business behavior. |
| **O — Open/Closed** | Add payment, shipping, or discount implementations behind contracts. | Repeatedly editing a large `switch` for every provider or rule. |
| **L — Liskov Substitution** | Implementations respect interface contracts, errors, and lifecycle semantics. | A fake implementation that silently ignores required operations. |
| **I — Interface Segregation** | Small contracts such as `IProductReader`, `IOrderRepository`, `IPaymentGateway`. | One enormous `IRepository` with dozens of unrelated methods. |
| **D — Dependency Inversion** | Application owns abstractions; Infrastructure implements them; DI wires concrete implementations. | Domain/Application directly creating SQL connections or payment SDK clients. |

SOLID is a design aid, not a requirement to create an interface for every class. Keep abstractions where they protect a boundary, support substitution, or simplify testing.

---

## 7. Design patterns and where to use them

| Pattern | E-commerce use | Guidance |
|---|---|---|
| Repository | Encapsulate meaningful aggregate persistence or complex queries | EF Core already provides repository/unit-of-work-like capabilities; avoid unnecessary wrappers. |
| Unit of Work | Commit related writes atomically | `DbContext` is normally the unit of work. |
| Strategy | Payment gateway, shipping quote, discount/tax policy | Select behavior through a stable contract. |
| Factory | Construct complex domain objects or provider clients | Keep creation rules in one place where complexity warrants it. |
| Specification | Reusable product filters or business predicates | Useful when predicates are composable; don't build a framework prematurely. |
| CQRS | Separate reads from writes where their needs differ | Can be lightweight; does not require separate databases. |
| Mediator / pipeline | Dispatch use cases and apply validation/logging behaviors | Optional; avoid indirection for its own sake. |
| Domain Events | Express an internal business fact such as `OrderPlaced` | Keep events focused on domain meaning. |
| Outbox | Persist events alongside business writes, then publish reliably | Use retries, idempotent handlers, monitoring, and dead-letter/recovery procedures. |
| Adapter | Wrap payment, shipping, email, and storage SDKs | Keep third-party types out of Domain/Application contracts. |
| Decorator | Add caching, metrics, or retry behavior around a service | Apply only when behavior is cross-cutting and well-defined. |

### 7.1 Example strategy contracts

```csharp
public interface IPaymentGateway
{
    string ProviderName { get; }

    Task<PaymentStartResult> StartPaymentAsync(
        PaymentRequest request,
        CancellationToken cancellationToken);

    Task<RefundResult> RefundAsync(
        RefundRequest request,
        CancellationToken cancellationToken);
}

public interface IShippingRateProvider
{
    Task<IReadOnlyList<ShippingQuote>> GetQuotesAsync(
        ShippingAddress destination,
        IReadOnlyList<ShipmentLine> items,
        CancellationToken cancellationToken);
}
```

The application depends on these interfaces; infrastructure contains provider-specific implementations. Payment results must be verified with the provider, not inferred from the browser redirect.

---

## 8. SQL Server setup — `MURUGAVEL-SADAG`

### 8.1 Connection string for local development

For Windows Integrated Authentication:

```text
Server=MURUGAVEL-SADAG;Database=CommerceDb;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;MultipleActiveResultSets=True
```

Important:
- This assumes `MURUGAVEL-SADAG` is a reachable SQL Server instance name on the machine/network.
- If it is a named instance, the format may be `Server=MURUGAVEL-SADAG\\INSTANCE_NAME;...`; verify the actual instance name in SQL Server Configuration Manager or SSMS.
- If the server is on another machine, use the appropriate hostname and network/firewall configuration.
- `TrustServerCertificate=True` is for local development only. Production should validate a trusted TLS certificate.
- Do not commit production credentials or secrets to Git.
- Use least-privilege database users/identities. Do not use a SQL Server sysadmin account for the application.
- The SQL Server service must be running, TCP/IP and firewall rules must match the intended connection method, and the chosen authentication mode must be enabled.

### 8.2 Development configuration

`Shop.WebApi/appsettings.Development.json`:

```json
{
  "ConnectionStrings": {
    "CommerceDb": "Server=MURUGAVEL-SADAG;Database=CommerceDb;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;MultipleActiveResultSets=True"
  }
}
```

For team development, use .NET user-secrets or environment variables instead of storing private credentials in the JSON file. A connection string in a local development file should never contain a production password.

### 8.3 Install EF Core provider and tooling

Run commands from the `backend/` directory after creating the projects:

```bash
dotnet new sln -n Shop
dotnet new classlib -n Shop.Domain -o src/Shop.Domain
dotnet new classlib -n Shop.Application -o src/Shop.Application
dotnet new classlib -n Shop.Infrastructure -o src/Shop.Infrastructure
dotnet new webapi -n Shop.WebApi -o src/Shop.WebApi

dotnet sln add src/Shop.Domain/Shop.Domain.csproj
dotnet sln add src/Shop.Application/Shop.Application.csproj
dotnet sln add src/Shop.Infrastructure/Shop.Infrastructure.csproj
dotnet sln add src/Shop.WebApi/Shop.WebApi.csproj

dotnet add src/Shop.Application/Shop.Application.csproj reference src/Shop.Domain/Shop.Domain.csproj
dotnet add src/Shop.Infrastructure/Shop.Infrastructure.csproj reference src/Shop.Application/Shop.Application.csproj
dotnet add src/Shop.Infrastructure/Shop.Infrastructure.csproj reference src/Shop.Domain/Shop.Domain.csproj
dotnet add src/Shop.WebApi/Shop.WebApi.csproj reference src/Shop.Application/Shop.Application.csproj
dotnet add src/Shop.WebApi/Shop.WebApi.csproj reference src/Shop.Infrastructure/Shop.Infrastructure.csproj

dotnet add src/Shop.Infrastructure package Microsoft.EntityFrameworkCore.SqlServer
dotnet add src/Shop.Infrastructure package Microsoft.EntityFrameworkCore.Design
dotnet tool install --global dotnet-ef
```

Keep the EF Core package major version aligned with the target .NET/EF Core version used by the solution.

### 8.4 Register the DbContext

In `Shop.Infrastructure/DependencyInjection.cs`:

```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Shop.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString =
            configuration.GetConnectionString("CommerceDb")
            ?? throw new InvalidOperationException(
                "Connection string 'CommerceDb' was not configured.");

        services.AddDbContext<CommerceDbContext>(options =>
            options.UseSqlServer(connectionString));

        // Register repository implementations, identity, payment adapters, etc.
        return services;
    }
}
```

Register application and infrastructure services from `Program.cs`. Keep secrets out of source control and ensure the configuration provider for the deployment environment supplies the connection string.

### 8.5 Migration commands

```bash
dotnet ef migrations add InitialCreate \
  --project src/Shop.Infrastructure \
  --startup-project src/Shop.WebApi \
  --output-dir Persistence/Migrations

dotnet ef database update \
  --project src/Shop.Infrastructure \
  --startup-project src/Shop.WebApi
```

Review generated migrations before applying them to shared or production databases. Use a controlled deployment process for production migrations; avoid automatically applying risky schema changes at every application startup.

---

## 9. Database design

Use normalized relational tables, explicit foreign keys, appropriate indexes, UTC timestamps, and decimal types for money. Store images/files in object storage or a media service and keep their URLs/keys in SQL Server rather than storing large image blobs by default.

### 9.1 Core tables and relationships

| Table | Key fields (illustrative) | Relationships / purpose |
|---|---|---|
| `AspNetUsers` / `Users` | `Id`, `Email`, `NormalizedEmail`, status, timestamps | Customer/admin identity. Prefer ASP.NET Core Identity unless there is a strong reason not to. |
| `AspNetRoles`, `AspNetUserRoles` | role/user IDs | Role membership. Enforce authorization in API policies. |
| `Addresses` | `Id`, `UserId`, recipient, address fields, country, postal code | A user can own multiple saved addresses. Copy selected address into order snapshot at checkout. |
| `Categories` | `Id`, `Name`, `Slug`, `ParentCategoryId`, `IsActive` | Optional hierarchy; unique slug. |
| `Products` | `Id`, `Name`, `Slug`, `SKU`, description, status, timestamps | Catalog product; unique SKU/slug as business rules require. |
| `ProductVariants` | `Id`, `ProductId`, `SKU`, option values, price override | Size/color or other purchasable variations. |
| `ProductImages` | `Id`, `ProductId`, storage key/URL, sort order, alt text | Multiple images per product/variant. |
| `ProductCategories` | `ProductId`, `CategoryId` | Use a join table if products can belong to multiple categories. |
| `InventoryItems` | `Id`, `VariantId`, `OnHand`, `Reserved`, row version | Stock tracking; define whether inventory is per warehouse. |
| `StockMovements` | `Id`, item ID, quantity delta, reason, reference, timestamp | Auditable stock changes. |
| `Carts` | `Id`, `UserId` or guest identifier, currency, timestamps | Active shopping cart. Avoid relying on cart prices as final order prices. |
| `CartItems` | `Id`, `CartId`, `VariantId`, quantity | Unique cart/variant combination where appropriate. |
| `Wishlists`, `WishlistItems` | user/list IDs, product/variant ID | Saved products. |
| `Coupons` | code, type, value, validity window, limits, active flag | Promotion definition. |
| `CouponRedemptions` | coupon, customer, order, timestamp | Enforce limits safely under concurrency. |
| `Orders` | `Id`, order number, customer, status, currency, totals, address snapshots, timestamps | Durable purchase record. |
| `OrderItems` | `Id`, `OrderId`, product/variant snapshot, SKU/name, quantity, unit price, tax, discount | Snapshot values so later catalog edits don't rewrite order history. |
| `Payments` | `Id`, order ID, provider, provider reference, amount, currency, status | Payment lifecycle and reconciliation. Never store raw card numbers or CVV. |
| `Refunds` | `Id`, payment/order IDs, amount, reason, provider reference, status | Partial/full refunds and auditability. |
| `Shipments` | `Id`, order ID, carrier, tracking number, status | Shipment and delivery tracking. |
| `Reviews` | product, user, rating, text, status, timestamps | Moderation and verified-purchase rules. |
| `AuditLogs` | actor, action, entity type/id, timestamp, correlation ID | Important administrative/security actions. |
| `OutboxMessages` | ID, type, payload, occurred/processed timestamps, attempts | Reliable asynchronous event delivery. |

### 9.2 Data integrity rules

- Use primary keys and foreign keys; don't rely on application code alone for referential integrity.
- Add unique constraints for normalized email, SKU, slug, order number, and coupon code where appropriate.
- Use `decimal(18,2)` only if the currency/business precision supports it; define currency explicitly and avoid floating-point for money.
- Store instants as UTC (`datetimeoffset` or a consistent UTC convention).
- Add row-version/concurrency control to inventory and other contested records.
- Define deletion policies carefully: products referenced by orders may need soft deactivation rather than hard deletion.
- Keep order-item product name, SKU, unit price, tax, discount, and address as snapshots.
- Index foreign keys and common filters/sorts based on observed queries.
- Consider filtered indexes for active products or pending outbox records when useful.
- Use transactions for order creation and stock reservation where the data lives in the same database.
- Use idempotency keys and uniqueness constraints to prevent duplicate checkout/payment processing.

### 9.3 Illustrative relationship diagram

```text
User 1 ─── * Address
User 1 ─── * Order
Category * ─── * Product
Product 1 ─── * ProductVariant
ProductVariant 1 ─── 1/* InventoryItem
Cart 1 ─── * CartItem ─── 1 ProductVariant
Order 1 ─── * OrderItem
Order 1 ─── * Payment
Payment 1 ─── * Refund
Order 1 ─── * Shipment
Order 1 ─── * OutboxMessage (via business event/reference)
```

The exact cardinality of inventory depends on whether stock is global or split across warehouses.

---

## 10. Example domain model

### 10.1 Order status

Use explicit state transitions rather than arbitrary status strings:

```text
PendingPayment
   ├── payment confirmed ──> Paid
   ├── payment failed ─────> PaymentFailed
   └── timeout/cancel ─────> Cancelled

Paid
   ├── fulfillment begins ─> Processing
   └── eligible cancellation/refund workflow

Processing -> Shipped -> Delivered
Delivered -> ReturnRequested -> Returned (if policy permits)
Paid/Processing -> RefundPending -> PartiallyRefunded or Refunded
```

The allowed transitions depend on the business policy. Enforce them in domain/application logic and record who/what caused important transitions.

### 10.2 Money value object (illustrative)

```csharp
public sealed record Money(decimal Amount, string Currency)
{
    public Money Add(Money other)
    {
        if (!StringComparer.OrdinalIgnoreCase.Equals(Currency, other.Currency))
            throw new InvalidOperationException("Currencies must match.");

        return new Money(Amount + other.Amount, Currency);
    }
}
```

For production, define rounding, scale, tax calculation, and currency conversion rules explicitly. Do not treat currency conversion as simple addition.

### 10.3 Entity invariants

A product should not be published without required catalog data. An order should not have negative quantities or totals. A refund cannot exceed the refundable amount. A stock reservation cannot over-reserve available inventory. Put these checks close to the domain/use-case behavior and test them.

---

## 11. API design and endpoint inventory

Use a versioned base path such as `/api/v1`. Return consistent error bodies, pagination metadata, correct HTTP status codes, and a correlation/trace ID. The table below is a planning inventory; exact endpoints depend on the chosen API style.

### 11.1 Public catalog

| Method | Endpoint | Purpose |
|---|---|---|
| `GET` | `/api/v1/categories` | List active categories |
| `GET` | `/api/v1/products` | Search/filter/sort/paginate active products |
| `GET` | `/api/v1/products/{idOrSlug}` | Product detail |
| `GET` | `/api/v1/products/{id}/reviews` | Published reviews |
| `GET` | `/api/v1/shipping/quotes` | Optional shipping quote preview |

### 11.2 Authentication and account

| Method | Endpoint | Purpose |
|---|---|---|
| `POST` | `/api/v1/auth/register` | Register |
| `POST` | `/api/v1/auth/login` | Sign in |
| `POST` | `/api/v1/auth/logout` | Sign out / revoke session |
| `POST` | `/api/v1/auth/forgot-password` | Start password reset |
| `POST` | `/api/v1/auth/reset-password` | Complete reset |
| `POST` | `/api/v1/auth/verify-email` | Verify email |
| `GET/PATCH` | `/api/v1/me` | Read/update own profile |
| `GET/POST/PATCH/DELETE` | `/api/v1/me/addresses` | Manage own addresses |

### 11.3 Cart, checkout, and orders

| Method | Endpoint | Purpose |
|---|---|---|
| `GET` | `/api/v1/cart` | Get active cart |
| `POST` | `/api/v1/cart/items` | Add item |
| `PATCH` | `/api/v1/cart/items/{id}` | Change quantity |
| `DELETE` | `/api/v1/cart/items/{id}` | Remove item |
| `POST` | `/api/v1/cart/merge` | Merge guest cart after login |
| `POST` | `/api/v1/checkout/quote` | Recalculate prices, taxes, discounts, shipping |
| `POST` | `/api/v1/orders` | Create order / start checkout |
| `GET` | `/api/v1/orders` | Current customer's order list |
| `GET` | `/api/v1/orders/{id}` | Own order detail |
| `POST` | `/api/v1/orders/{id}/cancel` | Request eligible cancellation |
| `POST` | `/api/v1/payments/webhooks/{provider}` | Provider webhook; verify signature |

Never accept a client-submitted total as authoritative. The server reloads products/prices, validates coupon eligibility, checks inventory, calculates totals, and creates the order.

### 11.4 Admin endpoints

- `POST/PATCH/DELETE /api/v1/admin/products`
- `POST/PATCH/DELETE /api/v1/admin/categories`
- `POST/PATCH /api/v1/admin/products/{id}/variants`
- `POST /api/v1/admin/inventory/adjustments`
- `GET/PATCH /api/v1/admin/orders`
- `POST /api/v1/admin/orders/{id}/shipments`
- `POST /api/v1/admin/orders/{id}/refunds`
- `POST/PATCH /api/v1/admin/coupons`
- `GET /api/v1/admin/reports/sales`
- `GET /api/v1/admin/audit-logs`

Admin routes must use server-side role/policy authorization. Hiding a button in React is not authorization.

### 11.5 API response guidelines

- `200 OK`: successful read or update with a response.
- `201 Created`: resource created; include a `Location` header where appropriate.
- `204 No Content`: successful operation with no response body.
- `400 Bad Request`: malformed request or validation failure.
- `401 Unauthorized`: missing/invalid authentication.
- `403 Forbidden`: authenticated but not authorized.
- `404 Not Found`: resource not found or deliberately concealed by access policy.
- `409 Conflict`: concurrency or state conflict.
- `429 Too Many Requests`: rate limit exceeded.
- `500`/`503`: unexpected/server/dependency errors, with safe public detail.

Use a consistent Problem Details style response and avoid leaking stack traces or secrets.

---

## 12. End-to-end checkout flow

```text
1. Customer browses products
2. React queries catalog API
3. Customer adds variants/quantities to cart
4. API validates product status and quantity rules
5. Checkout quote recalculates price, discount, tax, shipping
6. Customer confirms address and delivery method
7. API revalidates price/coupon/stock
8. API reserves inventory safely and creates pending order
9. API creates payment session with provider
10. Customer completes payment with provider
11. Provider calls signed webhook
12. API verifies signature and processes event idempotently
13. Payment/order state updates transactionally
14. Outbox worker sends confirmation and fulfillment event
15. Customer sees order status and shipment tracking
```

### 12.1 Reliability requirements

- Use an idempotency key for checkout/payment initiation where supported.
- Verify payment webhook signatures and timestamps according to provider guidance.
- Store provider event IDs and enforce uniqueness to reject duplicate processing.
- Treat browser redirects as user experience only, not proof of payment.
- Have a reconciliation process for pending/unknown payments.
- Reserve stock with concurrency checks; release reservations on expiry/failure according to policy.
- Use a durable outbox for post-commit work such as emails and integration events.
- Retry transient failures with bounded backoff and observable attempt counts.
- Do not store raw card data or CVV. Use provider-hosted/tokenized payment flows.

---

## 13. Security and privacy checklist

- [ ] Use HTTPS in all non-local environments.
- [ ] Use ASP.NET Core Identity or a proven identity provider for password/session handling.
- [ ] Hash passwords with a maintained, secure implementation; never encrypt/store plain-text passwords.
- [ ] Prefer secure, HttpOnly, SameSite cookies where the architecture supports them; define CSRF defenses.
- [ ] If using bearer tokens, keep access tokens short-lived and design refresh/revocation securely.
- [ ] Authorize every protected API operation, including ownership checks for customer orders/addresses.
- [ ] Validate all inputs on the server and use parameterized queries/EF Core safely.
- [ ] Rate-limit login, password reset, coupon attempts, and sensitive endpoints.
- [ ] Store secrets in environment configuration, user-secrets, managed identity, or a secret manager.
- [ ] Configure CORS to allow only known frontend origins.
- [ ] Avoid logging passwords, tokens, payment secrets, full addresses, or sensitive personal data.
- [ ] Validate uploads by content, size, type, and storage policy; never trust filenames.
- [ ] Protect admin routes with roles/policies and record important administrative actions.
- [ ] Verify webhook signatures and make webhook processing idempotent.
- [ ] Keep dependencies patched and run dependency/security scans.
- [ ] Set SQL permissions to least privilege and encrypt traffic.
- [ ] Define retention, deletion, consent, and privacy practices appropriate to the region.
- [ ] Test access-control failures and cross-customer ID tampering.

---

## 14. Error handling, observability, and operations

### 14.1 Error handling

- Use a centralized exception handler/middleware.
- Convert known application errors into stable public error codes.
- Return validation errors in a consistent field-to-message structure.
- Include a trace/correlation ID in responses and logs.
- Do not return exception stack traces to clients.
- Distinguish retryable dependency failures from business-rule failures.

### 14.2 Logging and metrics

Track:
- Request duration and status code.
- API error rate and dependency failures.
- Checkout conversion and payment success/failure rates.
- Pending orders and stale payment states.
- Stock reservation conflicts and low-stock thresholds.
- Outbox queue depth, retries, and oldest unprocessed message.
- SQL connection pool/slow-query behavior.
- Background job failures.

Avoid personal or payment-sensitive data in telemetry. Define alerts and ownership for production signals.

### 14.3 Health checks and backup

- Expose liveness and readiness health checks.
- Verify SQL connectivity without leaking connection details.
- Set up automated database backups and retention.
- Test restore procedures periodically; a backup that has never been restored is unverified.
- Document schema migration, rollback, and incident procedures.
- Keep staging and production data access separate.

---

## 15. Testing strategy

### 15.1 Unit tests

Test domain rules and application use cases without a live external provider:
- Price and discount calculations.
- Coupon validity and usage limits.
- Order state transitions.
- Refund amount rules.
- Stock reservation rules.
- Customer ownership and authorization decisions.
- Validation and error mapping.

### 15.2 Integration tests

Test API + real SQL Server-compatible behavior in an isolated test database:
- EF mappings and migrations.
- Unique constraints and foreign keys.
- Transaction boundaries and concurrency.
- Auth policies and ownership checks.
- Duplicate webhook delivery.
- Outbox persistence and retry handling.

Avoid assuming an in-memory database behaves exactly like SQL Server. Use disposable SQL Server containers/instances or a dedicated test database when SQL-specific behavior matters.

### 15.3 Frontend tests

- Form validation and accessible labels.
- Loading/error/empty states.
- Product filtering and pagination.
- Cart quantity and removal behavior.
- Auth route behavior.
- Query invalidation after mutations.
- Error messages that do not leak internal details.

### 15.4 End-to-end tests

Critical journeys:
1. Browse catalog → product detail → add to cart.
2. Register/login → merge guest cart.
3. Checkout → provider sandbox payment → order confirmation.
4. Refresh/reopen account → order history remains correct.
5. Admin creates product → product appears in storefront.
6. Admin adjusts stock → checkout respects new availability.
7. Duplicate payment webhook does not duplicate payment/order side effects.
8. Customer A cannot view or cancel Customer B's order.

---

## 16. Local development runbook

### Prerequisites

- Supported .NET SDK matching the project target.
- Node.js LTS and npm/pnpm.
- SQL Server and SQL Server Management Studio (SSMS) if desired.
- Git.
- Optional Docker for repeatable local dependencies.

### Sequence

1. Confirm SQL Server service and instance `MURUGAVEL-SADAG` are running.
2. Connect through SSMS using the intended authentication method.
3. Create projects and solution references as in Section 8.
4. Configure `ConnectionStrings:CommerceDb` using development secrets.
5. Create `CommerceDb` through migrations.
6. Add controlled, non-sensitive seed data for local development.
7. Configure API settings for allowed frontend origin and authentication.
8. Run the API and confirm Swagger/OpenAPI and health endpoints.
9. Create the React app and configure `VITE_API_BASE_URL`.
10. Run frontend and backend tests.
11. Test the catalog and checkout with a payment-provider sandbox.
12. Validate admin authorization and customer data isolation.

### Typical commands

```bash
# Frontend (from frontend/)
npm install
npm run dev
npm run test
npm run build

# Backend (from backend/)
dotnet restore
dotnet build
dotnet test
dotnet run --project src/Shop.WebApi
```

The exact scripts depend on the generated project and chosen package manager.

---

## 17. Environment configuration

Frontend `.env.example`:

```dotenv
VITE_API_BASE_URL=https://localhost:7001
```

Backend environment variables can use the .NET double-underscore convention, for example:

```text
ConnectionStrings__CommerceDb=...
```

Do not put production secrets in a checked-in `.env` file. Separate configuration by environment and validate required settings at startup. Keep payment sandbox credentials separate from production credentials.

---

## 18. CI/CD and deployment plan

A practical pipeline:

1. Restore dependencies.
2. Format/lint and static analysis.
3. Build frontend and backend.
4. Run unit tests.
5. Run integration tests against an isolated SQL Server test database.
6. Run dependency and secret scanning.
7. Build immutable artifacts/container images.
8. Deploy to staging.
9. Run smoke tests and key browser journeys.
10. Apply reviewed database migrations using a controlled step.
11. Approve production deployment.
12. Monitor error rate, checkout success, SQL health, and background jobs.
13. Keep a documented rollback/forward-fix plan.

Production checklist:
- TLS certificates and secure headers.
- Correct CORS origins.
- Secret manager/managed identity.
- SQL backups and restore test.
- Database least-privilege access.
- Health checks, logs, alerts, dashboards.
- Payment provider production configuration and webhook URL.
- Email sender/domain configuration.
- Product image storage/CDN.
- Rate limiting and bot/abuse controls.
- Privacy/legal content appropriate to the selling region.

---

## 19. Implementation backlog by phase

### Phase 1 — Foundation
- [ ] Create monorepo and solution.
- [ ] Configure TypeScript strict mode and backend code style.
- [ ] Establish Clean Architecture project references.
- [ ] Configure SQL Server and EF Core migrations.
- [ ] Add centralized error handling and OpenAPI.
- [ ] Add CI build/test pipeline and environment configuration.

### Phase 2 — Identity
- [ ] Registration/login/logout.
- [ ] Email verification and password reset.
- [ ] Roles and authorization policies.
- [ ] Profile and address management.
- [ ] Auth, ownership, and security tests.

### Phase 3 — Catalog
- [ ] Categories, products, variants, images.
- [ ] Public listing, search, filters, sort, pagination.
- [ ] Product detail and SEO metadata.
- [ ] Admin product/category CRUD.
- [ ] Database indexes and query tests.

### Phase 4 — Cart and pricing
- [ ] Guest and signed-in carts.
- [ ] Quantity and availability checks.
- [ ] Cart merge after sign-in.
- [ ] Server-side price/discount/tax/shipping calculation.
- [ ] Coupon eligibility and redemption concurrency.

### Phase 5 — Orders and payments
- [ ] Order and order-item snapshots.
- [ ] Inventory reservation and release.
- [ ] One provider sandbox integration.
- [ ] Signed, idempotent webhooks.
- [ ] Payment/order state machine.
- [ ] Outbox, confirmation emails, reconciliation.

### Phase 6 — Fulfillment and administration
- [ ] Inventory adjustments and stock history.
- [ ] Shipment/tracking management.
- [ ] Cancellation, return, and refund workflow.
- [ ] Reviews and moderation.
- [ ] Sales reports and audit logs.

### Phase 7 — Release readiness
- [ ] Unit, integration, and E2E coverage.
- [ ] Accessibility and responsive review.
- [ ] Security and dependency scan.
- [ ] Load/performance tests for key endpoints.
- [ ] Backup restore test and runbooks.
- [ ] Staging acceptance and production monitoring.

---

## 20. Definition of done

A feature is not complete merely because the screen works. For each use case, verify:

- [ ] Business rules are implemented in the backend.
- [ ] Authorization and ownership checks are present.
- [ ] Request validation and useful error responses are defined.
- [ ] Persistence changes have a reviewed migration.
- [ ] Logs and trace IDs support debugging without exposing secrets.
- [ ] Unit/integration tests cover important success and failure cases.
- [ ] Frontend loading, empty, error, success, and disabled states exist.
- [ ] Accessibility and mobile behavior are checked.
- [ ] API documentation and operational notes are updated.
- [ ] Rollback/recovery behavior is understood for critical flows.

---

## 21. Important design decisions to record

Create Architecture Decision Records (ADRs) for:
1. Authentication model (Identity cookies vs token-based).
2. Guest cart and cart-merge behavior.
3. Money/currency/rounding rules.
4. Tax and shipping responsibility.
5. Inventory reservation timing and expiration.
6. Payment provider and webhook recovery.
7. Product image storage and CDN.
8. Migration deployment strategy.
9. Logging/monitoring and retention.
10. Whether/when a module should become a separate service.

Record the context, options, decision, and consequences. Revisit decisions when requirements change.

---

## 22. Final recommended build order

**Foundation → Identity → Catalog → Cart → Pricing → Checkout → Payments → Orders → Admin → Fulfillment → Reporting → Production hardening.**

The most important quality rule is to keep the browser as a presentation layer and the backend as the authority for price, stock, permissions, order state, and payment confirmation. Keep business rules in the Domain/Application layers, infrastructure details behind interfaces, and SQL Server integrity rules in the database as well as in application logic.
